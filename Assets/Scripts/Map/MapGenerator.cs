using System;
using System.Collections.Generic;
using System.Linq;
using StateManager;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace Map
{
    /// <summary>
    /// Builds a run's map: layers of nodes from a single start to a single boss, with paths between neighboring
    /// layers. Node types are random within rules: the second layer is a fight, events and rests don't come twice
    /// in a row, and shops sit on evenly spaced layers. Draws from the map random only, always in the same order,
    /// so a seed always makes the same map.
    /// </summary>
    public class MapGenerator
    {
        /// <summary>The layer right after the start, which is always a regular fight: the run's first fight.</summary>
        public const int FirstFightLayer = 1;

        private readonly MapState _map;
        private readonly RandomState _random;
        private readonly Action<MapNode> _onNodeClicked;
        private readonly List<List<MapNode>> _layers = new List<List<MapNode>>();

        public MapGenerator(MapState map, RandomState random, Action<MapNode> onNodeClicked)
        {
            _map = map;
            _random = random;
            _onNodeClicked = onNodeClicked;
        }

        private int LayerCount => _map.layers;

        public List<List<MapNode>> Generate()
        {
            HashSet<int> shopLayers = ShopLayers();
            for (int i = 0; i < LayerCount; i++)
                _layers.Add(BuildLayer(i, shopLayers.Contains(i)));

            for (int i = 0; i < LayerCount - 1; i++)
                ConnectLayers(i);

            return _layers;
        }

        private List<MapNode> BuildLayer(int layerIndex, bool isShopLayer)
        {
            // A single start and a single end.
            int nodeCount = layerIndex == 0 || layerIndex == LayerCount - 1
                ? 1
                : _random.Next(_map.minNodesPerLayer, _map.maxNodesPerLayer);

            float startY = -((nodeCount - 1) * _map.nodeSpacing) / 2f;
            int shopIndex = isShopLayer ? _random.Next(0, nodeCount) : -1;
            bool previousLayerHasEvent = LayerHasTarget(layerIndex - 1, MapTarget.Event);
            bool previousLayerHasRest = LayerHasTarget(layerIndex - 1, MapTarget.Campfire);

            List<MapNode> layer = new List<MapNode>();
            for (int j = 0; j < nodeCount; j++)
            {
                Vector3 position = new Vector3(
                    layerIndex * _map.layerSpacing,
                    startY + j * _map.nodeSpacing + (float)_random.NextDouble() * (-_map.yjitter - _map.yjitter) +
                    -_map.yjitter,
                    0f);

                // The type is rolled even for the shop node, so the rolls after it stay the same.
                GameObject prefab = RandomPrefabForLayer(layerIndex, nodeCount);
                if (j == shopIndex)
                    prefab = Prefab("shop");
                prefab = ApplyTargetRules(prefab, layerIndex, nodeCount, previousLayerHasEvent, previousLayerHasRest);

                GameObject nodeObject = Object.Instantiate(prefab, Prefab("anchor").transform);
                nodeObject.transform.localPosition = position;
                MapNode node = nodeObject.GetComponent<MapNode>();
                // Set before the node's Start, which picks its encounter by layer.
                if (node != null)
                    node.layerIndex = layerIndex;
                nodeObject.GetComponent<Button>().onClick.AddListener(() => _onNodeClicked(node));
                layer.Add(node);
            }

            return layer;
        }

        // Paths from one layer to the next (adjusted to respect single source/sink feasibility). Every node gets
        // at least one way forward and one way in, to the nearest node up or down with room, then a few extra paths
        // at random. Nodes have a limit on paths out and in, lifted for the single start (it must reach every node
        // after it) and the single end (it must take every node before it).
        private void ConnectLayers(int layerIndex)
        {
            List<MapNode> parents = _layers[layerIndex];
            List<MapNode> children = _layers[layerIndex + 1];

            Dictionary<MapNode, int> outDegree = parents.ToDictionary(node => node, node => node.children.Count);
            Dictionary<MapNode, int> inDegree = children.ToDictionary(node => node, _ => 0);

            int maxOut = layerIndex == 0
                ? Mathf.Max(_map.maxOutPerNode, children.Count)
                : _map.maxOutPerNode;
            int maxIn = layerIndex == LayerCount - 2 && children.Count == 1
                ? Mathf.Max(_map.maxInPerNode, parents.Count)
                : _map.maxInPerNode;

            void AddPath(MapNode parent, MapNode child)
            {
                if (parent.children.Contains(child) || outDegree[parent] >= maxOut || inDegree[child] >= maxIn)
                    return;

                parent.children.Add(child);
                outDegree[parent]++;
                inDegree[child]++;
            }

            foreach (MapNode parent in parents)
            {
                MapNode child = NearestByHeight(parent, children.Where(node => inDegree[node] < maxIn)) ??
                                children[_random.Next(0, children.Count)];
                AddPath(parent, child);
            }

            foreach (MapNode child in children)
            {
                if (inDegree[child] > 0)
                    continue;

                MapNode parent = NearestByHeight(child, parents.Where(node => outDegree[node] < maxOut)) ??
                                 parents[_random.Next(0, parents.Count)];
                AddPath(parent, child);
            }

            foreach (MapNode parent in parents)
            {
                if (outDegree[parent] >= maxOut || _random.NextDouble() > _map.extraEdgeChance)
                    continue;

                MapNode child = NearestByHeight(parent, children.Where(node =>
                    inDegree[node] < maxIn && !parent.children.Contains(node)));
                if (child != null)
                    AddPath(parent, child);
            }
        }

        // The first of the candidates closest in height to the node, or null when there are none.
        private static MapNode NearestByHeight(MapNode node, IEnumerable<MapNode> candidates)
        {
            MapNode nearest = null;
            float nearestDistance = float.MaxValue;
            foreach (MapNode candidate in candidates)
            {
                float distance = Mathf.Abs(node.transform.localPosition.y - candidate.transform.localPosition.y);
                if (distance < nearestDistance)
                {
                    nearest = candidate;
                    nearestDistance = distance;
                }
            }

            return nearest;
        }

        // numShops layers, spread evenly from layer 3 to the one before the boss.
        private HashSet<int> ShopLayers()
        {
            HashSet<int> shopLayers = new HashSet<int>();

            int start = 3;
            int end = LayerCount - 2;
            int count = _map.numShops;

            if (count <= 0 || end < start)
                return shopLayers;

            if (count == 1)
            {
                shopLayers.Add(start);
                return shopLayers;
            }

            double step = (double)(end - start) / (count - 1);
            for (int i = 0; i < count; i++)
                shopLayers.Add((int)Math.Round(start + i * step));

            return shopLayers;
        }

        // Middle layers: 15% events, 60% fights, 25% hard fights (a fight on the first layers, or alone in a layer).
        private GameObject RandomPrefabForLayer(int layerIndex, int nodeCount)
        {
            if (layerIndex == 0)
                return Prefab("start");

            if (layerIndex == LayerCount - 1)
                return Prefab("boss");

            float roll = (float)_random.NextDouble();
            if (roll < 0.15f)
                return Prefab("event");

            if (roll < 0.75f || layerIndex <= 2)
                return Prefab("enemy");

            return roll < 1f && nodeCount > 1 ? Prefab("hard") : Prefab("enemy");
        }

        // Turns a rolled node into a fight where it would break a rule.
        private GameObject ApplyTargetRules(
            GameObject prefab,
            int layerIndex,
            int nodeCount,
            bool previousLayerHasEvent,
            bool previousLayerHasRest)
        {
            if (layerIndex == 0 || layerIndex >= LayerCount - 1)
                return prefab;

            if (layerIndex == FirstFightLayer)
                return Prefab("enemy");

            MapNode node = prefab.GetComponent<MapNode>();
            MapTarget target = node != null ? node.target : MapTarget.Enemy;

            bool breaksRule = target == MapTarget.Boss ||
                              (nodeCount == 1 && target == MapTarget.HardEnemy) ||
                              (target == MapTarget.Event && previousLayerHasEvent) ||
                              (target == MapTarget.Campfire && previousLayerHasRest);
            return breaksRule ? Prefab("enemy") : prefab;
        }

        private bool LayerHasTarget(int layerIndex, MapTarget target)
        {
            return layerIndex >= 0 &&
                   layerIndex < _layers.Count &&
                   _layers[layerIndex].Any(node => node != null && node.target == target);
        }

        private GameObject Prefab(string key)
        {
            return _map.goList.GetValue(key);
        }
    }
}
