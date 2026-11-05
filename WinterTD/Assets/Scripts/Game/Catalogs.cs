using System;
using System.Collections.Generic;
using UnityEngine;

namespace WinterTD.Game
{
    /// <summary>
    /// 에셋 키(id) → 프리팹. 키는 Core.Database 의 Id 와 Tools/asset_manifest.json 과 같다.
    /// 비어 있는 항목은 BoardView 가 기본 도형으로 대체하므로 아트 없이도 바로 플레이 가능.
    /// 규칙: 타워 = "{id}_lv{1..3}" 또는 "{id}", 병사 = "{id}", 이펙트 = "fx_*"
    /// </summary>
    [CreateAssetMenu(menuName = "Winter TD/View Catalog")]
    public sealed class ViewCatalog : ScriptableObject
    {
        [Serializable] public sealed class Entry { public string id; public GameObject prefab; }
        public List<Entry> entries = new List<Entry>();
        private Dictionary<string, GameObject> _map;

        public GameObject Get(string id)
        {
            if (_map == null)
            {
                _map = new Dictionary<string, GameObject>();
                foreach (var e in entries) if (e != null && e.prefab != null && !string.IsNullOrEmpty(e.id)) _map[e.id] = e.prefab;
            }
            return _map.TryGetValue(id, out var p) ? p : null;
        }

        public void Set(string id, GameObject prefab)
        {
            entries.RemoveAll(e => e.id == id);
            entries.Add(new Entry { id = id, prefab = prefab });
            _map = null;
        }
    }

    /// <summary>
    /// 사운드 키 → 클립(여러 개면 랜덤). 키 목록은 Docs/AssetPipeline.md 참고.
    /// bgm_* : ACE-Step, sfx_* : Stable Audio, vo_* : Qwen3-TTS
    /// </summary>
    [CreateAssetMenu(menuName = "Winter TD/Audio Catalog")]
    public sealed class AudioCatalog : ScriptableObject
    {
        [Serializable]
        public sealed class Entry
        {
            public string id;
            public AudioClip[] clips;
            [Range(0f, 1f)] public float volume = 1f;
            [Tooltip("같은 소리 최소 재생 간격(초). 화살 수십 발이 동시에 터지는 것 방지")]
            public float minInterval = 0.05f;
        }
        public List<Entry> entries = new List<Entry>();
        private Dictionary<string, Entry> _map;

        public Entry Get(string id)
        {
            if (_map == null)
            {
                _map = new Dictionary<string, Entry>();
                foreach (var e in entries) if (e != null && !string.IsNullOrEmpty(e.id)) _map[e.id] = e;
            }
            return _map.TryGetValue(id, out var x) ? x : null;
        }

        public void Set(string id, AudioClip[] clips, float volume = 1f)
        {
            entries.RemoveAll(e => e.id == id);
            entries.Add(new Entry { id = id, clips = clips, volume = volume });
            _map = null;
        }
    }
}
