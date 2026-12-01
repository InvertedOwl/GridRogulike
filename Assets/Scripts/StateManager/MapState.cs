using System;
using System.Collections.Generic;
using Entities.Enemies;
using Map;
using ScriptableObjects;
using Serializer;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.UI.Extensions;
using Util;

namespace StateManager
{
    public class MapState: GameState
    {
        public EasePosition window;
        public bool hasSetup;

        public GOList goList;
        
        public int layers = 6; 
        public int minNodesPerLayer = 1;
        public int maxNodesPerLayer = 3;
        
        public float layerSpacing = 5f; 
        public float nodeSpacing = 3f;
        public float yjitter = 50f;
        
        public float extraEdgeChance = 0.55f;
        public int maxOutPerNode   = 3;
        public int maxInPerNode    = 2;

        public int mapOffset = 100;
        public int tempMapOffset = 0;
        public int scrollDistance = 120;

        public int numShops = 5;
        public EncounterDatabase encounterDatabase;

        public static MapSaveData mapSaveData;

        private List<GameObject> linesList = new List<GameObject>();
        private readonly Dictionary<EnemyType, HashSet<EncounterData>> usedEncountersByType = new();
        
        public MapNode currentNode;
        public List<List<MapNode>> mapLayers = new List<List<MapNode>>();
        
        public static MapState Instance;

        public static void ResetStatics()
        {
            mapSaveData = null;
            Instance = null;
        }

        public void Awake ()
        {
            Instance = this;
        }

        public RandomState mapRandom = RunInfo.NewRandom("map");

        public override void Enter()
        {
            if (!hasSetup)
            {
                hasSetup = true;
                SetupMap();
            }

            PlayWindowInSound();
            window.SendToLocation(new Vector3(0, 20, 0));

            DrawConnections();
            tempMapOffset = 0;

            if (mapSaveData != null)
            {
                if (TryApplySaveData(mapSaveData))
                {
                    UpdateCurrentNode();
                    DrawConnections();
                    MoveMap();
                }
                else
                {
                    Debug.LogWarning("Map save data did not match the generated map. Falling back to the start node.");
                    currentNode = mapLayers[0][0];
                    UpdateCurrentNode();
                    DrawConnections();
                    MoveMap();
                }
                mapSaveData = null;
            }
            else
            {
                MoveMap();
            }

            // MapState builds/restores its persistent map inside Enter, so refresh the checkpoint after that setup.
            SaveFile.currentJSON = SaveFile.ToJSON();
            SaveGameObject.PersistCheckpoint();
        }
        
        public void SetMapState()
        {
            GameStateManager.Instance.Change<MapState>();
        }

        private void UpdateCurrentNode()
        {
            foreach (List<MapNode> layer in mapLayers)
            {
                foreach (MapNode node in layer)
                {
                    node.GetComponent<Button>().interactable = false;
                }
            }

            foreach (MapNode child in currentNode.children)
            {
                child.GetComponent<Button>().interactable = true;
            }

            Vector3 newPos = currentNode.transform.localPosition;
            // newPos.x = -mapOffset;
            
            goList.GetValue("player").transform.localPosition = newPos;
        }

        private void ClickNode(MapNode node)
        {
            currentNode = node;
            UpdateCurrentNode();
            int layerIndex = GetLayerIndex(node);
            PlayingState.MapProgressLayer = layerIndex;
            PlayingState.MapProgressLayerCount = layers;
            if (RunInfo.Instance != null)
                RunInfo.Instance.Difficulty = layerIndex;

            PlayingState.RewardMoney = node.rewardMoney;
            PlayingState.encounterData = node.encounterData;

            if (node.target == MapTarget.Enemy || node.target == MapTarget.HardEnemy || node.target == MapTarget.Boss)
            {
                GameStateManager.Instance.Change<PlayingState>();
            }

            if (node.target == MapTarget.Campfire)
            {
                GameStateManager.Instance.Change<CampfireState>();
            }

            if (node.target == MapTarget.Event)
            {
                GameStateManager.Instance.Change<EventState>();
            }
            
        }

        public void GenerateMap()
        {
            ResetMapGenerationRandoms();
            ClearGeneratedMapObjects();
            mapLayers.Clear();
            usedEncountersByType.Clear();

            // Ensure we have at least 2 layers to have a start and an end
            layers = Mathf.Max(2, layers);

            HashSet<int> shopLayers = GetShopLayers();
            
            for (int i = 0; i < layers; i++)
            {
                // --- Force single start and single end ---
                int nodeCount;
                if (i == 0) nodeCount = 1;                         // single start
                else if (i == layers - 1) nodeCount = 1;           // single end
                else nodeCount = mapRandom.Next(minNodesPerLayer, maxNodesPerLayer);

                List<MapNode> layer = new List<MapNode>();

                float totalHeight = (nodeCount - 1) * nodeSpacing;
                float startY = -totalHeight / 2f;

                int shopIndex = shopLayers.Contains(i) ? mapRandom.Next(0, nodeCount) : -1;
                bool previousLayerHasEvent = LayerHasTarget(i - 1, MapTarget.Event);
                bool previousLayerHasRest = LayerHasTarget(i - 1, MapTarget.Campfire);

                
                for (int j = 0; j < nodeCount; j++)
                {
                    Vector3 pos = new Vector3(
                        i * layerSpacing,
                        startY + j * nodeSpacing + ((float) mapRandom.NextDouble() * (-yjitter - yjitter)) + -yjitter,
                        0f
                    );

                    GameObject target = GetRandomTargetForLayer(i, nodeCount);


                    // If node is the picked node from the given layer and is the correct layer, spawn the shop.
                    if (j == shopIndex)
                    {
                        target = goList.GetValue("shop");
                    }

                    target = ApplyMapTargetRules(target, i, nodeCount, previousLayerHasEvent, previousLayerHasRest);
                    
                    GameObject nodeObj = Instantiate(target, goList.GetValue("anchor").transform);
                    nodeObj.transform.localPosition = pos;
                    MapNode node = nodeObj.GetComponent<MapNode>();
                    nodeObj.GetComponent<Button>().onClick.AddListener(() =>
                    {
                        ClickNode(node);
                    });
                    layer.Add(node);
                }

                mapLayers.Add(layer);
            }

            // - Courtesy of ChatGPT - (adjusted to respect single source/sink feasibility)
            for (int i = 0; i < layers - 1; i++)
            {
                var A = mapLayers[i];
                var B = mapLayers[i + 1];

                // Track in/out degrees without changing your MapNode type
                Dictionary<MapNode,int> inDeg  = new Dictionary<MapNode,int>();
                Dictionary<MapNode,int> outDeg = new Dictionary<MapNode,int>();
                foreach (var n in A) outDeg[n] = n.children.Count; // probably 0 right now
                foreach (var n in B) inDeg[n]  = 0;

                // --- Per-band degree caps (lifted on edges touching single start/single end) ---
                int maxOutThisBand = (i == 0) 
                    ? Mathf.Max(maxOutPerNode, B.Count)          // single source must be able to parent everyone in B
                    : maxOutPerNode;

                int maxInNextBand = (i == layers - 2 && B.Count == 1)
                    ? Mathf.Max(maxInPerNode, A.Count)           // single sink must be able to accept all parents from A
                    : maxInPerNode;

                // Helper to add an edge respecting (possibly lifted) degree caps
                bool AddEdge(MapNode from, MapNode to)
                {
                    if (from.children.Contains(to)) return false;
                    if (outDeg[from] >= maxOutThisBand) return false;
                    if (inDeg[to]    >= maxInNextBand) return false;

                    from.children.Add(to);
                    outDeg[from]++; inDeg[to]++;
                    return true;
                }

                // A) Give every node in A at least one child (prefer closest-by-Y with free capacity)
                foreach (var from in A)
                {
                    MapNode best = null; float bestDist = float.MaxValue;
                    foreach (var to in B)
                    {
                        if (inDeg[to] >= maxInNextBand) continue;
                        float d = Mathf.Abs(from.transform.localPosition.y - to.transform.localPosition.y);
                        if (d < bestDist) { best = to; bestDist = d; }
                    }
                    if (best == null) best = B[mapRandom.Next(0, B.Count)]; // fallback
                    AddEdge(from, best);
                }

                // B) Ensure every node in B has at least one parent (choose closest A with spare out-degree)
                foreach (var to in B)
                {
                    if (inDeg[to] > 0) continue;

                    MapNode best = null; float bestDist = float.MaxValue;
                    foreach (var from in A)
                    {
                        if (outDeg[from] >= maxOutThisBand) continue;
                        float d = Mathf.Abs(from.transform.localPosition.y - to.transform.localPosition.y);
                        if (d < bestDist) { best = from; bestDist = d; }
                    }
                    if (best == null) best = A[mapRandom.Next(0, A.Count)]; // fallback
                    AddEdge(best, to);
                }

                // C) Optional extras: at most a couple per node, and only with some probability
                foreach (var from in A)
                {
                    if (outDeg[from] >= maxOutThisBand) continue;
                    if (mapRandom.NextDouble() > extraEdgeChance) continue;

                    MapNode best = null; float bestDist = float.MaxValue;
                    foreach (var to in B)
                    {
                        if (inDeg[to] >= maxInNextBand) continue;
                        if (from.children.Contains(to)) continue;
                        float d = Mathf.Abs(from.transform.localPosition.y - to.transform.localPosition.y);
                        if (d < bestDist) { best = to; bestDist = d; }
                    }
                    if (best != null) AddEdge(from, best);
                }
            }

            Debug.Log("Map generated with " + layers + " layers.");
        }

        public EncounterData GetRandomEncounter(EnemyType enemyType, RandomState random)
        {
            const float encounterDifficulty = 0f;
            random ??= RunInfo.NewRandom("encounters");
            EncounterData encounter = null;
            if (!usedEncountersByType.TryGetValue(enemyType, out HashSet<EncounterData> usedEncounters))
            {
                usedEncounters = new HashSet<EncounterData>();
                usedEncountersByType.Add(enemyType, usedEncounters);
            }

            if (encounterDatabase != null)
                encounter = encounterDatabase.GetRandomEncounter(encounterDifficulty, enemyType, random, usedEncounters);

            if (encounter == null)
            {
                EnemyData fallbackEncounterData = GetComponent<EnemyData>();
                if (fallbackEncounterData != null)
                    encounter = fallbackEncounterData.GetRandomEncounter(encounterDifficulty, enemyType, random, usedEncounters);
            }

            if (encounter != null)
                return encounter.CreateRuntimeCopy(random.Next());

            if (encounterDatabase == null && GetComponent<EnemyData>() == null)
            {
                Debug.LogError("MapState has no EncounterDatabase assigned and no EnemyData fallback component.");
            }
            else
            {
                // Not fatal: a node with no encounter is skipped when the player enters it.
                Debug.LogWarning($"No {enemyType} encounter can be picked at difficulty {encounterDifficulty}, so this " +
                                 $"{enemyType} map node will be skipped. Add a {enemyType} encounter whose difficulty range " +
                                 "covers it (Tools > Encounter Builder).");
            }

            return null;
        }

        private void ClearGeneratedMapObjects()
        {
            foreach (GameObject line in linesList)
            {
                if (line != null)
                    Destroy(line);
            }
            linesList.Clear();

            if (goList == null || !goList.HasValue("anchor"))
                return;

            Transform anchor = goList.GetValue("anchor").transform;
            for (int i = anchor.childCount - 1; i >= 0; i--)
            {
                Transform child = anchor.GetChild(i);
                if (child.GetComponent<MapNode>() != null ||
                    child.GetComponent<UILineRenderer>() != null)
                {
                    Destroy(child.gameObject);
                }
            }
        }

        private void ResetMapGenerationRandoms()
        {
            mapRandom = RunInfo.ResetRandom("map");
            MapNode.guidRandom = RunInfo.ResetRandom("mnguid");
        }
        
        private void DrawConnections()
        {
            linesList.ForEach(Destroy);
            linesList.Clear();
            
            foreach (var layer in mapLayers)
            {
                foreach (var node in layer)
                {
                    foreach (MapNode child in node.children)
                    {
                        GameObject lineObj = Instantiate(goList.GetValue("line"), goList.GetValue("anchor").transform);
                        lineObj.transform.localPosition = Vector2.zero;
                        lineObj.transform.SetSiblingIndex(0);
                        UILineRenderer lr = lineObj.GetComponent<UILineRenderer>();
                        linesList.Add(lr.gameObject);

                        Vector2[] points = new Vector2[2];
                        points[0] = node.transform.localPosition;
                        points[1] = child.transform.localPosition;
                        lr.Points = points;

                        // Highlight lines that connect from OR to the current node
                        if (node == currentNode)
                        {
                            lr.LineThickness = 4f; // thick connection (active)
                        }
                        else
                        {
                            lr.LineThickness = 2f; // thin connection (inactive)
                            lr.color = Color.darkGray;
                        }
                    }
                }
            }
        }

        public MapSaveData GetSaveData()
        {
            if (mapLayers.Count == 0 || currentNode == null)
            {
                return null;
            }

            int layerIndex = GetLayerIndex(currentNode);
            if (layerIndex < 0)
            {
                return null;
            }

            int nodeIndex = mapLayers[layerIndex].IndexOf(currentNode);
            if (nodeIndex < 0)
            {
                return null;
            }

            return new MapSaveData
            {
                currentLayer = layerIndex,
                currentNodeInLayer = nodeIndex,
                tempMapOffset = tempMapOffset,
            };
        }

        private bool TryApplySaveData(MapSaveData data)
        {
            if (data.currentLayer < 0 || data.currentLayer >= mapLayers.Count)
            {
                return false;
            }

            List<MapNode> layer = mapLayers[data.currentLayer];
            if (data.currentNodeInLayer < 0 || data.currentNodeInLayer >= layer.Count)
            {
                return false;
            }

            currentNode = layer[data.currentNodeInLayer];
            tempMapOffset = data.tempMapOffset;
            return true;
        }

        public static void LoadFromSaveData(MapSaveData data)
        {
            mapSaveData = data;
        }
        
        private HashSet<int> GetShopLayers()
        {
            HashSet<int> shopLayers = new HashSet<int>();

            int start = 3;
            int end = layers - 2;
            int count = numShops;

            if (count <= 0 || end < start)
                return shopLayers;

            if (count == 1)
            {
                shopLayers.Add(start);
                return shopLayers;
            }

            double step = (double)(end - start) / (count - 1);
            for (int i = 0; i < count; i++)
            {
                int value = (int)Math.Round(start + i * step);
                shopLayers.Add(value);
            }

            return shopLayers;
        }

        private GameObject GetRandomTargetForLayer(int layerIndex, int nodeCount)
        {
            if (layerIndex == 0)
            {
                return goList.GetValue("start");
            }
            
            if (layerIndex < layers - 1)
            {
                float random = (float) mapRandom.NextDouble();
                
                if (random >= 0 && random < 0.15f)
                    return goList.GetValue("event");
                
                if ((random >= 0.15f && random < 0.75f) || layerIndex <= 2)
                    return goList.GetValue("enemy");
                
                if (random >= 0.75f && random < 1f)
                    return nodeCount > 1 ? goList.GetValue("hard") : goList.GetValue("enemy");

                return goList.GetValue("enemy");
            }
            
            return goList.GetValue("boss");
        }

        private GameObject ApplyMapTargetRules(
            GameObject target,
            int layerIndex,
            int nodeCount,
            bool previousLayerHasEvent,
            bool previousLayerHasRest)
        {
            if (layerIndex == 0 || layerIndex >= layers - 1)
                return target;

            if (layerIndex == 1)
                return goList.GetValue("enemy");

            MapTarget targetType = GetTargetType(target);

            if (targetType == MapTarget.Boss)
                return goList.GetValue("enemy");

            if (nodeCount == 1 && targetType == MapTarget.HardEnemy)
                return goList.GetValue("enemy");

            if (targetType == MapTarget.Event && previousLayerHasEvent)
                return goList.GetValue("enemy");

            if (targetType == MapTarget.Campfire && previousLayerHasRest)
                return goList.GetValue("enemy");

            return target;
        }

        private bool LayerHasTarget(int layerIndex, MapTarget target)
        {
            if (layerIndex < 0 || layerIndex >= mapLayers.Count)
                return false;

            foreach (MapNode node in mapLayers[layerIndex])
            {
                if (node != null && node.target == target)
                    return true;
            }

            return false;
        }

        private MapTarget GetTargetType(GameObject target)
        {
            MapNode mapNode = target.GetComponent<MapNode>();
            return mapNode != null ? mapNode.target : MapTarget.Enemy;
        }

        private void SetupMap()
        {
            GenerateMap();
            currentNode = mapLayers[0][0];
            UpdateCurrentNode();
            Debug.Log("Map generated with " + layers + " layers.");
            DrawConnections();
        }

        public void Update()
        {
            float scroll = Input.GetAxis("Mouse ScrollWheel");
            if (scroll > 0f)
            {
                tempMapOffset += scrollDistance;
                MoveMap();
            } else if (scroll < 0f)
            {
                tempMapOffset -= scrollDistance;
                MoveMap();
            }
        }
        
        private void MoveMap()
        {
            HoverStateInvalidator.ReleaseAll();
            tempMapOffset = (int) Mathf.Clamp(tempMapOffset, -((GetLayerIndex(currentNode)) * layerSpacing), (layers * layerSpacing) - (2 * mapOffset) - ((GetLayerIndex(currentNode)) * layerSpacing));
            goList.GetValue("anchor").GetComponent<LerpPosition>().targetLocation = new Vector3((-(GetLayerIndex(currentNode)) * layerSpacing) - mapOffset - tempMapOffset, 0, 0);
            goList.GetValue("player").transform.SetAsLastSibling();
        }

        private int GetLayerIndex(MapNode node)
        {
            for (int i = 0; i < mapLayers.Count; i++)
            {
                if (mapLayers[i].Contains(node))
                    return i;
            }

            return -1;
        }

        public bool IsCurrentNodeInFinalLayer()
        {
            return currentNode != null &&
                   mapLayers.Count > 0 &&
                   mapLayers[mapLayers.Count - 1].Contains(currentNode);
        }

        public override void Exit()
        {
            PlayWindowOutSound();
            window.SendToLocation(new Vector2(0, 750));
        }
    }
}
