using System.Collections.Generic;
using UnityEngine;
using WinterTD.Core;

namespace WinterTD.Game
{
    /// <summary>
    /// 한 번에 보드 하나만 그린다. 상대 화면 보기 = Bind(다른 보드) 로 즉시 재구성.
    /// 시뮬레이션 상태를 매 프레임 읽어서 맞추는 방식(상태 동기화)이라 어떤 보드로 바꿔도 바로 정확하다.
    /// 좌표: 시뮬 (x, y) → 월드 (x - 3, 0, y - 5). 1칸 = 1m.
    /// </summary>
    public sealed class BoardView : MonoBehaviour
    {
        public ViewCatalog Catalog;
        public Board Bound { get; private set; }
        public (int x, int y)? Selected;

        private Transform _static, _dynamic;
        private readonly Dictionary<int, TowerView> _towers = new Dictionary<int, TowerView>();
        private readonly Dictionary<int, SoldierView> _soldiers = new Dictionary<int, SoldierView>();
        private readonly List<Projectile> _projectiles = new List<Projectile>();
        private readonly Dictionary<string, Stack<GameObject>> _pool = new Dictionary<string, Stack<GameObject>>();
        private readonly HashSet<int> _seen = new HashSet<int>();
        private readonly List<int> _remove = new List<int>();
        private GameObject _selection, _rangeRing;
        private MaterialPropertyBlock _mpb;

        private sealed class TowerView { public GameObject Go; public int Level; public TowerType Type; public Transform Head; public float Recoil; public Vector3 BaseScale; }
        private sealed class SoldierView { public GameObject Go; public Transform HpFill; public string Key; public float Flash; public bool Prim; }
        private sealed class Projectile { public GameObject Go; public Vector3 From, To; public float T, Duration; public string Key; public float Arc; }

        public static Vector3 ToWorld(FixVec2 p, float yUp = 0f) => new Vector3(p.X.ToFloat() - 3f, yUp, p.Y.ToFloat() - 5f);
        public static Vector3 ToWorld(int x, int y, float yUp = 0f) => new Vector3(x - 3f, yUp, y - 5f);

        public static bool WorldToCell(Vector3 w, out int x, out int y)
        {
            x = Mathf.RoundToInt(w.x + 3f);
            y = Mathf.RoundToInt(w.z + 5f);
            return BoardLayout.InBounds(x, y);
        }

        private void Awake() { _mpb = new MaterialPropertyBlock(); }

        public void Bind(Board board)
        {
            if (Bound == board) return;
            Bound = board;
            Selected = null;
            if (_static != null) Destroy(_static.gameObject);
            if (_dynamic != null) Destroy(_dynamic.gameObject);
            _towers.Clear(); _soldiers.Clear(); _projectiles.Clear(); _pool.Clear();
            _static = new GameObject("Static").transform; _static.SetParent(transform, false);
            _dynamic = new GameObject("Dynamic").transform; _dynamic.SetParent(transform, false);
            if (board != null) BuildStatic(board.Layout);
        }

        // ───────────────────────── 정적 지형 ─────────────────────────
        private void BuildStatic(BoardLayout layout)
        {
            var frame = Catalog != null ? Catalog.Get("map_frame") : null;
            if (frame != null) Instantiate(frame, _static);
            else
            {
                var ground = Primitive(PrimitiveType.Cube, _static, Palette.SnowShadow);
                ground.transform.localPosition = new Vector3(0, -0.6f, 0);
                ground.transform.localScale = new Vector3(BoardLayout.Width + 1.2f, 1f, BoardLayout.Height + 1.2f);
            }
            // 칸 타일: Blender 의 tile_snow / tile_path (윗면이 y=0), 없으면 기본 도형
            var snowTile = Catalog != null ? Catalog.Get("tile_snow") : null;
            var pathTile = Catalog != null ? Catalog.Get("tile_path") : null;
            for (int y = 0; y < BoardLayout.Height; y++)
                for (int x = 0; x < BoardLayout.Width; x++)
                {
                    bool path = layout.IsPath(x, y);
                    var prefab = path ? pathTile : snowTile;
                    if (prefab != null)
                    {
                        var t = Instantiate(prefab, _static);
                        t.transform.localPosition = ToWorld(x, y);
                        t.transform.localRotation = Quaternion.Euler(0, ((x * 7 + y * 3) % 4) * 90f, 0); // 반복감 줄이기
                        continue;
                    }
                    var tile = Primitive(PrimitiveType.Cube, _static, path ? Palette.Path : ((x + y) % 2 == 0 ? Palette.Snow : Color.Lerp(Palette.Snow, Palette.SnowShadow, 0.35f)));
                    tile.transform.localPosition = ToWorld(x, y, path ? -0.12f : -0.05f);
                    tile.transform.localScale = new Vector3(0.96f, 0.1f, 0.96f);
                }

            var gate = Spawn("prop_gate", _static, PrimitiveType.Cube, Palette.Wraith);
            gate.transform.localPosition = ToWorld(layout.Gate.x, layout.Gate.y + 1);
            if (Catalog == null || Catalog.Get("prop_gate") == null) { gate.transform.localScale = new Vector3(1.2f, 1.2f, 0.3f); gate.transform.localPosition += Vector3.up * 0.6f; }

            var core = Spawn("prop_core", _static, PrimitiveType.Cylinder, Palette.Ember);
            core.transform.localPosition = ToWorld(layout.Core.x, layout.Core.y);
            if (Catalog == null || Catalog.Get("prop_core") == null) { core.transform.localScale = new Vector3(0.9f, 0.5f, 0.9f); core.transform.localPosition += Vector3.up * 0.5f; }

            _selection = Primitive(PrimitiveType.Cube, _static, new Color(1f, 0.85f, 0.3f));
            _selection.transform.localScale = new Vector3(1f, 0.04f, 1f);
            _selection.SetActive(false);
            _rangeRing = Primitive(PrimitiveType.Cylinder, _static, new Color(0.5f, 0.85f, 1f));
            _rangeRing.SetActive(false);
        }

        // ───────────────────────── 프레임 동기화 ─────────────────────────
        public void Sync(Match match, float dt)
        {
            if (Bound == null) return;
            SyncTowers(dt);
            SyncSoldiers(match, dt);
            TickProjectiles(dt);
            SyncSelection();
        }

        private void SyncTowers(float dt)
        {
            _seen.Clear();
            foreach (var t in Bound.Towers)
            {
                _seen.Add(t.Id);
                if (!_towers.TryGetValue(t.Id, out var v) || v.Level != t.Level)
                {
                    if (v != null) Release(v.Go);
                    v = new TowerView { Level = t.Level, Type = t.Type };
                    string key = TowerKey(t.Type, t.Level, out bool fromCatalog);
                    v.Go = Acquire(key, _dynamic, PrimitiveType.Cylinder, Palette.Tower(t.Type));
                    v.Go.transform.localPosition = ToWorld(t.X, t.Y);
                    if (!fromCatalog)
                    {
                        float h = 0.5f + 0.25f * t.Level;
                        v.Go.transform.localScale = new Vector3(0.7f, h * 0.5f, 0.7f);
                        v.Go.transform.localPosition += Vector3.up * h * 0.5f;
                    }
                    v.Head = v.Go.transform.Find("Head"); // Blender에서 회전부 오브젝트 이름을 "Head" 로
                    v.BaseScale = v.Go.transform.localScale;
                    _towers[t.Id] = v;
                }
                if (v.Recoil > 0f)
                {
                    // 발사 시 살짝 부풀었다 돌아오는 반동
                    v.Recoil = Mathf.Max(0f, v.Recoil - dt * 6f);
                    float k = 1f + v.Recoil * 0.12f;
                    v.Go.transform.localScale = new Vector3(v.BaseScale.x * k, v.BaseScale.y, v.BaseScale.z * k);
                }
            }
            RemoveMissing(_towers, v => { v.Go.transform.localScale = v.BaseScale; Release(v.Go); });
        }

        private string TowerKey(TowerType t, int level, out bool fromCatalog)
        {
            var def = Database.Tower(t);
            string withLevel = def.Id + "_lv" + level;
            if (Catalog != null && Catalog.Get(withLevel) != null) { fromCatalog = true; return withLevel; }
            fromCatalog = Catalog != null && Catalog.Get(def.Id) != null;
            return fromCatalog ? def.Id : "prim_tower_" + (int)t + "_" + level;
        }

        private void SyncSoldiers(Match match, float dt)
        {
            _seen.Clear();
            foreach (var s in Bound.Soldiers)
            {
                if (!s.Alive) continue;
                _seen.Add(s.Id);
                var target = ToWorld(s.Pos);
                if (!_soldiers.TryGetValue(s.Id, out var v))
                {
                    var def = s.Def;
                    bool has = Catalog != null && Catalog.Get(def.Id) != null;
                    string key = has ? def.Id : "prim_soldier_" + (int)s.Type + "_" + s.Sender;
                    v = new SoldierView { Key = key, Prim = !has };
                    v.Go = Acquire(key, _dynamic, s.Type == SoldierType.IceGolem || s.Type == SoldierType.Yeti ? PrimitiveType.Cube : PrimitiveType.Capsule, Palette.Soldier(s.Type, s.Sender));
                    if (!has)
                    {
                        float size = s.Type == SoldierType.Yeti ? 0.75f : s.Type == SoldierType.IceGolem ? 0.5f : s.Type == SoldierType.SledScout ? 0.28f : 0.35f;
                        v.Go.transform.localScale = Vector3.one * size;
                    }
                    v.Go.transform.localPosition = target;
                    v.HpFill = EnsureHpBar(v.Go.transform);
                    _soldiers[s.Id] = v;
                }
                var tr = v.Go.transform;
                var cur = tr.localPosition;
                var dir = target - cur;
                dir.y = 0f;
                if (dir.sqrMagnitude > 0.0001f) tr.localRotation = Quaternion.Slerp(tr.localRotation, Quaternion.LookRotation(dir), dt * 12f);
                // 시뮬 20Hz → 화면 60Hz 보간
                float yLift = v.Prim ? tr.localScale.y * 0.5f : 0f; // 프리팹은 피벗이 발밑
                tr.localPosition = Vector3.Lerp(cur, new Vector3(target.x, yLift, target.z), 1f - Mathf.Exp(-dt * 18f));
                if (v.HpFill != null)
                {
                    float r = Mathf.Clamp01(s.Hp / (float)s.MaxHp);
                    v.HpFill.localScale = new Vector3(r, 1f, 1f);
                    v.HpFill.localPosition = new Vector3((r - 1f) * 0.5f, 0f, 0f);
                }
                if (v.Prim)
                {
                    // 기본 도형일 때만 색으로 상태 표시 (아트가 들어오면 프리팹의 머티리얼/이펙트가 담당)
                    var baseCol = Palette.Soldier(s.Type, s.Sender);
                    if (s.SlowTicks > 0) baseCol = Color.Lerp(baseCol, Palette.Ice, 0.6f);
                    if (v.Flash > 0f) { baseCol = Color.Lerp(baseCol, Color.white, v.Flash); v.Flash = Mathf.Max(0f, v.Flash - dt * 8f); }
                    Tint(v.Go, baseCol);
                }
            }
            RemoveMissing(_soldiers, v => Release(v.Go));
        }

        private Transform EnsureHpBar(Transform parent)
        {
            var bar = parent.Find("HpBar");
            if (bar == null)
            {
                bar = new GameObject("HpBar").transform;
                bar.SetParent(parent, false);
                var bg = Primitive(PrimitiveType.Quad, bar, new Color(0, 0, 0, 0.6f));
                bg.name = "Bg";
                bg.transform.localScale = new Vector3(1f, 0.14f, 1f);
                var fill = Primitive(PrimitiveType.Quad, bar, Palette.Danger);
                fill.name = "Fill";
                fill.transform.localScale = new Vector3(1f, 0.14f, 1f);
                fill.transform.localPosition = new Vector3(0, 0, -0.01f);
            }
            float s = parent.localScale.x > 0 ? 1f / parent.localScale.x : 1f;
            bar.localScale = new Vector3(0.8f * s, s, s);
            bar.localPosition = new Vector3(0, 1.4f, 0);
            bar.rotation = Quaternion.Euler(70f, 0, 0); // 탑다운 카메라를 향하도록
            var f = bar.Find("Fill");
            return f;
        }

        // ───────────────────────── 이벤트 기반 연출 ─────────────────────────
        public void OnTowerFired(MatchEvent e)
        {
            Tower tower = null;
            foreach (var t in Bound.Towers) if (t.Id == e.A) { tower = t; break; }
            if (tower == null) return;
            if (_towers.TryGetValue(tower.Id, out var tv)) tv.Recoil = 1f;
            string key = tower.Type == TowerType.SnowMortar ? "proj_snowball" : tower.Type == TowerType.FrostSpire ? "proj_frost_orb" : "proj_icicle";
            var go = Acquire(key, _dynamic, PrimitiveType.Sphere, tower.Type == TowerType.SnowMortar ? Color.white : Palette.Ice);
            if (Catalog == null || Catalog.Get(key) == null) go.transform.localScale = Vector3.one * (tower.Type == TowerType.SnowMortar ? 0.3f : 0.15f);
            var from = ToWorld(tower.X, tower.Y, 1.0f);
            _projectiles.Add(new Projectile
            {
                Go = go, From = from, To = ToWorld(e.Pos, 0.4f), Key = key,
                Duration = e.Value / (float)GameRules.TicksPerSecond,
                Arc = tower.Type == TowerType.SnowMortar ? 1.6f : 0.15f,
            });
            if (tv?.Head != null)
            {
                var d = ToWorld(e.Pos) - tv.Head.position; d.y = 0;
                if (d.sqrMagnitude > 0.001f) tv.Head.rotation = Quaternion.LookRotation(d);
            }
        }

        public void OnSoldierHit(MatchEvent e)
        {
            if (_soldiers.TryGetValue(e.A, out var v)) v.Flash = 1f;
        }

        public Vector3 SoldierWorldPos(int id, Vector3 fallback) => _soldiers.TryGetValue(id, out var v) ? v.Go.transform.position : fallback;

        private void TickProjectiles(float dt)
        {
            for (int i = _projectiles.Count - 1; i >= 0; i--)
            {
                var p = _projectiles[i];
                p.T += dt;
                float k = p.Duration <= 0f ? 1f : Mathf.Clamp01(p.T / p.Duration);
                var pos = Vector3.Lerp(p.From, p.To, k);
                pos.y += Mathf.Sin(k * Mathf.PI) * p.Arc;
                p.Go.transform.localPosition = pos;
                if (k >= 1f) { Release(p.Go); _projectiles.RemoveAt(i); }
            }
        }

        private void SyncSelection()
        {
            if (_selection == null) return;
            if (Selected.HasValue)
            {
                var (x, y) = Selected.Value;
                _selection.SetActive(true);
                _selection.transform.localPosition = ToWorld(x, y, 0.02f);
                var t = Bound.TowerAt(x, y);
                if (t != null && t.Def.Role == TowerRole.Defense)
                {
                    float r = t.Def.Range[t.LevelIndex].ToFloat();
                    _rangeRing.SetActive(true);
                    _rangeRing.transform.localPosition = ToWorld(x, y, 0.01f);
                    _rangeRing.transform.localScale = new Vector3(r * 2f, 0.005f, r * 2f);
                }
                else _rangeRing.SetActive(false);
            }
            else
            {
                _selection.SetActive(false);
                _rangeRing.SetActive(false);
            }
        }

        // ───────────────────────── 풀 / 유틸 ─────────────────────────
        private GameObject Spawn(string key, Transform parent, PrimitiveType fallback, Color color)
        {
            var prefab = Catalog != null ? Catalog.Get(key) : null;
            return prefab != null ? Instantiate(prefab, parent) : Primitive(fallback, parent, color);
        }

        private GameObject Acquire(string key, Transform parent, PrimitiveType fallback, Color color)
        {
            if (_pool.TryGetValue(key, out var stack) && stack.Count > 0)
            {
                var g = stack.Pop();
                g.SetActive(true);
                return g;
            }
            var go = Spawn(key, parent, fallback, color);
            go.name = key;
            return go;
        }

        private void Release(GameObject go)
        {
            if (go == null) return;
            go.SetActive(false);
            if (!_pool.TryGetValue(go.name, out var stack)) _pool[go.name] = stack = new Stack<GameObject>();
            stack.Push(go);
        }

        private void RemoveMissing<T>(Dictionary<int, T> dict, System.Action<T> release)
        {
            _remove.Clear();
            foreach (var kv in dict) if (!_seen.Contains(kv.Key)) _remove.Add(kv.Key);
            foreach (var id in _remove) { release(dict[id]); dict.Remove(id); }
        }

        private GameObject Primitive(PrimitiveType type, Transform parent, Color color)
        {
            var go = GameObject.CreatePrimitive(type);
            var col = go.GetComponent<Collider>();
            if (col != null) Destroy(col);
            go.transform.SetParent(parent, false);
            Tint(go, color);
            return go;
        }

        private void Tint(GameObject go, Color c)
        {
            var r = go.GetComponent<Renderer>();
            if (r == null) return;
            r.GetPropertyBlock(_mpb);
            _mpb.SetColor("_BaseColor", c); // URP
            _mpb.SetColor("_Color", c);     // Built-in
            r.SetPropertyBlock(_mpb);
        }
    }
}
