using System;
using System.Collections.Generic;
using System.Linq;
using Grid;
using TMPro;
using UnityEngine;

namespace Types.Statuses
{
    public class StatusManager : MonoBehaviour
    {
        public Transform iconParent;
        public GOList goList;
        
        public List<AbstractStatus> statusList = new List<AbstractStatus>();

        private Dictionary<System.Type, GameObject> _iconCache = new();
        private Dictionary<System.Type, TextMeshPro> _textCache = new();

        private void Start()
        {
            CacheIcon<PoisonStatus>("Poison");
            CacheIcon<FrostStatus>("Frost");
            CacheIcon<BuffedStatus>("Buffed");
            CacheIcon<DazedStatus>("Dazed");
            CacheIcon<RestlessStatus>("Restless");
            CacheIcon<FallStatus>("Fall");
            CacheIcon<ShockedStatus>("Shocked");
            CacheIcon<EnergeticStatus>("Energetic");
            CacheIcon<ExcitedStatus>("Excited");
            CacheIcon<FrozenStatus>("Frost");
            CacheIcon<SleepyStatus>("Sleepy");
            CacheIcon<RangedStatus>("Ranged");
            CacheIcon<HasteStatus>("Haste");
            CacheIcon<BlindStatus>("Blind");
            CacheIcon<VolatileStatus>("Volatile");
            CacheIcon<DizzyStatus>("Dizzy");
            CacheIcon<ShieldCarryoverStatus>("ShieldCarryover");
            // Powers (PowerStatus) get no icon on purpose: they show on the PowerShelf, off the entity.
        }

        private void CacheIcon<T>(string name) where T : AbstractStatus
        {
            if (goList == null || !goList.HasValue(name))
                return;

            var icon = goList.GetValue(name);
            if (icon == null)
                return;

            _iconCache[typeof(T)] = icon;
            _textCache[typeof(T)] = icon.GetComponentInChildren<TextMeshPro>();
            icon.SetActive(false);
        }

        public void UpdateStatuses(List<AbstractStatus> statuses)
        {
            foreach (var kv in _iconCache)
                kv.Value.SetActive(false);

            List<AbstractStatus> toRemove = new List<AbstractStatus>();
            
            foreach (var status in statuses.ToList())
            {
                if (status.Amount <= 0)
                {
                    toRemove.Add(status);
                    continue;
                }

                var type = status.GetType();
                if (_iconCache.TryGetValue(type, out var icon) || TryCreateIcon(status, out icon))
                {
                    icon.SetActive(true);
                    if (_textCache.TryGetValue(type, out TextMeshPro text) && text != null)
                        text.text = (Math.Max(status.Amount, 1)).ToString();
                }
            }

            foreach (var status in toRemove)
            {
                statusList.Remove(status);
            }
             
        }

        // A status with no icon built into the prefab (see AbstractStatus.IconKey) gets a copy of another status icon
        // showing its own sprite. The copy sits next to the others, so the icon layout places it like them.
        private bool TryCreateIcon(AbstractStatus status, out GameObject icon)
        {
            icon = null;
            if (string.IsNullOrEmpty(status.IconKey))
                return false;

            GameObject template = _iconCache.Values.FirstOrDefault(cached => cached != null);
            Sprite sprite = HexGridManager.Instance != null && HexGridManager.Instance.spriteDatabase != null
                ? HexGridManager.Instance.spriteDatabase.Get(status.IconKey)?.sprite
                : null;
            if (template == null || sprite == null)
                return false;

            icon = Instantiate(template, template.transform.parent);
            icon.name = status.GetType().Name;
            if (icon.TryGetComponent(out SpriteRenderer spriteRenderer))
                spriteRenderer.sprite = sprite;

            _iconCache[status.GetType()] = icon;
            _textCache[status.GetType()] = icon.GetComponentInChildren<TextMeshPro>();
            return true;
        }

        public void ClearStatuses()
        {
            statusList.Clear();
            UpdateStatuses(statusList);
        }


        public void Update()
        {
            UpdateStatuses(statusList);
        }
    }
}
