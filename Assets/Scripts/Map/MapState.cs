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
    /// <summary>
    /// The run's map: made once per run (see <see cref="MapGenerator"/>), then shown between nodes. Clicking a
    /// node the current one leads to enters it; the mouse wheel scrolls the map.
    /// </summary>
    public class MapState : GameState
    {
        public static MapState Instance;
        public static MapSaveData mapSaveData;

        public EasePosition window;
        public bool hasSetup;
        public GOList goList;

        [Header("Generation")]
        public int layers = 6;
        public int minNodesPerLayer = 1;
        public int maxNodesPerLayer = 3;
        public float layerSpacing = 5f;
        public float nodeSpacing = 3f;
        public float yjitter = 50f;
        public float extraEdgeChance = 0.55f;
        public int maxOutPerNode = 3;
        public int maxInPerNode = 2;
        public int numShops = 5;
        public EncounterDatabase encounterDatabase;

        [Header("Scrolling")]
        public int mapOffset = 100;
        public int tempMapOffset = 0;
        public int scrollDistance = 120;

        public MapNode currentNode;
        public List<List<MapNode>> mapLayers = new List<List<MapNode>>();

        private RandomState _mapRandom = RunInfo.NewRandom("map");
        private readonly List<GameObject> _lines = new List<GameObject>();
        // Encounters already used this run, so nodes don't repeat one while others are left.
        private readonly Dictionary<EnemyType, HashSet<EncounterData>> _usedEncountersByType = new();

        public static void ResetStatics()
        {
            mapSaveData = null;
            Instance = null;
        }

        public static void LoadFromSaveData(MapSaveData data)
        {
            mapSaveData = data;
        }

        private void Awake()
        {
            Instance = this;
        }

        private void Update()
        {
            float scroll = Input.GetAxis("Mouse ScrollWheel");
            if (scroll == 0f)
                return;

            tempMapOffset += scroll > 0f ? scrollDistance : -scrollDistance;
            MoveMap();
        }

        public override void Enter()
        {
            if (!hasSetup)
            {
                hasSetup = true;
                GenerateMap();
                currentNode = mapLayers[0][0];
                UpdateCurrentNode();
                DrawConnections();
            }

            PlayWindowInSound();
            window.SendToLocation(new Vector3(0, 20, 0));

            DrawConnections();
            tempMapOffset = 0;

            if (mapSaveData != null)
            {
                if (!TryApplySaveData(mapSaveData))
                {
                    Debug.LogWarning("Map save data did not match the generated map. Falling back to the start node.");
                    currentNode = mapLayers[0][0];
                }

                UpdateCurrentNode();
                DrawConnections();
                mapSaveData = null;
            }

            MoveMap();

            // MapState builds/restores its persistent map inside Enter, so refresh the checkpoint after that setup.
            SaveFile.currentJSON = SaveFile.ToJSON();
            SaveGameObject.PersistCheckpoint();
        }

        public override void Exit()
        {
            PlayWindowOutSound();
            window.SendToLocation(new Vector2(0, 750));
        }

        public MapSaveData GetSaveData()
        {
            int layerIndex = GetLayerIndex(currentNode);
            int nodeIndex = layerIndex >= 0 ? mapLayers[layerIndex].IndexOf(currentNode) : -1;
            if (currentNode == null || nodeIndex < 0)
                return null;

            return new MapSaveData
            {
                currentLayer = layerIndex,
                currentNodeInLayer = nodeIndex,
                tempMapOffset = tempMapOffset,
            };
        }

        public bool IsCurrentNodeInFinalLayer()
        {
            return currentNode != null &&
                   mapLayers.Count > 0 &&
                   mapLayers[mapLayers.Count - 1].Contains(currentNode);
        }

        /// <summary>
        /// Picks an encounter of this type not used yet this run, from the encounter database (or an EnemyData
        /// component on this object if there's none). Null when there's nothing to pick; the node is skipped then.
        /// startingCombat: the node is the run's first fight (see EncounterData.startingCombat).
        /// </summary>
        public EncounterData GetRandomEncounter(EnemyType enemyType, RandomState random, bool startingCombat = false)
        {
            const float encounterDifficulty = 0f;
            random ??= RunInfo.NewRandom("encounters");
            if (!_usedEncountersByType.TryGetValue(enemyType, out HashSet<EncounterData> usedEncounters))
            {
                usedEncounters = new HashSet<EncounterData>();
                _usedEncountersByType.Add(enemyType, usedEncounters);
            }

            EncounterData encounter = null;
            if (encounterDatabase != null)
                encounter = encounterDatabase.GetRandomEncounter(
                    encounterDifficulty, enemyType, random, usedEncounters, startingCombat);

            EnemyData fallbackEncounterData = GetComponent<EnemyData>();
            if (encounter == null && fallbackEncounterData != null)
                encounter = fallbackEncounterData.GetRandomEncounter(encounterDifficulty, enemyType, random, usedEncounters);

            if (encounter != null)
                return encounter.CreateRuntimeCopy(random.Next());

            if (encounterDatabase == null && fallbackEncounterData == null)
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

        private void GenerateMap()
        {
            _mapRandom = RunInfo.ResetRandom("map");
            MapNode.guidRandom = RunInfo.ResetRandom("mnguid");
            ClearGeneratedMapObjects();
            _usedEncountersByType.Clear();

            // At least a start and an end.
            layers = Mathf.Max(2, layers);
            mapLayers.Clear();
            mapLayers.AddRange(new MapGenerator(this, _mapRandom, ClickNode).Generate());
        }

        private bool TryApplySaveData(MapSaveData data)
        {
            if (data.currentLayer < 0 || data.currentLayer >= mapLayers.Count)
                return false;

            List<MapNode> layer = mapLayers[data.currentLayer];
            if (data.currentNodeInLayer < 0 || data.currentNodeInLayer >= layer.Count)
                return false;

            currentNode = layer[data.currentNodeInLayer];
            tempMapOffset = data.tempMapOffset;
            return true;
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

            switch (node.target)
            {
                case MapTarget.Enemy:
                case MapTarget.HardEnemy:
                case MapTarget.Boss:
                    GameStateManager.Instance.Change<PlayingState>();
                    break;
                case MapTarget.Campfire:
                    GameStateManager.Instance.Change<CampfireState>();
                    break;
                case MapTarget.Event:
                    GameStateManager.Instance.Change<EventState>();
                    break;
            }
        }

        // Only the nodes the current one leads to can be clicked, and the player marker moves to it.
        private void UpdateCurrentNode()
        {
            foreach (List<MapNode> layer in mapLayers)
            {
                foreach (MapNode node in layer)
                    node.GetComponent<Button>().interactable = currentNode.children.Contains(node);
            }

            goList.GetValue("player").transform.localPosition = currentNode.transform.localPosition;
        }

        // A line for every path. Paths out of the current node are thick; the rest are thin and gray.
        private void DrawConnections()
        {
            _lines.ForEach(Destroy);
            _lines.Clear();

            foreach (List<MapNode> layer in mapLayers)
            {
                foreach (MapNode node in layer)
                {
                    foreach (MapNode child in node.children)
                    {
                        GameObject lineObject = Instantiate(goList.GetValue("line"), goList.GetValue("anchor").transform);
                        lineObject.transform.localPosition = Vector2.zero;
                        lineObject.transform.SetSiblingIndex(0);
                        _lines.Add(lineObject);

                        UILineRenderer line = lineObject.GetComponent<UILineRenderer>();
                        line.Points = new Vector2[] { node.transform.localPosition, child.transform.localPosition };
                        if (node == currentNode)
                        {
                            line.LineThickness = 4f;
                        }
                        else
                        {
                            line.LineThickness = 2f;
                            line.color = Color.darkGray;
                        }
                    }
                }
            }
        }

        private void ClearGeneratedMapObjects()
        {
            foreach (GameObject line in _lines)
            {
                if (line != null)
                    Destroy(line);
            }

            _lines.Clear();

            if (goList == null || !goList.HasValue("anchor"))
                return;

            Transform anchor = goList.GetValue("anchor").transform;
            for (int i = anchor.childCount - 1; i >= 0; i--)
            {
                Transform child = anchor.GetChild(i);
                if (child.GetComponent<MapNode>() != null || child.GetComponent<UILineRenderer>() != null)
                    Destroy(child.gameObject);
            }
        }

        // Centers the map on the current layer, shifted by however far the player scrolled (kept on the map).
        private void MoveMap()
        {
            HoverStateInvalidator.ReleaseAll();

            float currentLayerX = GetLayerIndex(currentNode) * layerSpacing;
            tempMapOffset = (int)Mathf.Clamp(
                tempMapOffset,
                -currentLayerX,
                layers * layerSpacing - 2 * mapOffset - currentLayerX);
            goList.GetValue("anchor").GetComponent<LerpPosition>().targetLocation =
                new Vector3(-currentLayerX - mapOffset - tempMapOffset, 0, 0);
            goList.GetValue("player").transform.SetAsLastSibling();
        }

        private int GetLayerIndex(MapNode node)
        {
            return mapLayers.FindIndex(layer => layer.Contains(node));
        }
    }
}
