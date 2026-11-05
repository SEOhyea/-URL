using System.Collections.Generic;
using UnityEngine;
using WinterTD.Core;

namespace WinterTD.Game
{
    /// <summary>
    /// 이벤트 → 파티클 프리팹(fx_*). 프리팹이 없으면 작은 기본 파편으로 대체.
    /// Wan2.2 로 만든 루프 영상을 플립북 텍스처로 구워 파티클에 쓰는 방법은 Docs/AssetPipeline.md 참고.
    /// </summary>
    public sealed class FxDirector : MonoBehaviour
    {
        public ViewCatalog Catalog;
        public BoardView View;
        public CameraRig Rig;
        private readonly List<(GameObject go, float until, Vector3 vel)> _live = new List<(GameObject, float, Vector3)>();
        private MaterialPropertyBlock _mpb;

        private void Awake() { _mpb = new MaterialPropertyBlock(); }

        public void OnEvent(MatchEvent e, int watchedBoard, int me)
        {
            if (e.Type == MatchEventType.CoreDamaged && e.Board == me && Rig != null) Rig.Shake(0.25f);
            if (e.Board != watchedBoard || View == null || View.Bound == null) return;
            switch (e.Type)
            {
                case MatchEventType.TowerFired: View.OnTowerFired(e); break;
                case MatchEventType.SoldierHit:
                    View.OnSoldierHit(e);
                    Spawn((TowerType)e.B == TowerType.SnowMortar ? "fx_snow_burst" : (TowerType)e.B == TowerType.FrostSpire ? "fx_frost_nova" : "fx_ice_shard", BoardView.ToWorld(e.Pos, 0.4f), Palette.Ice, 3, 0.35f);
                    break;
                case MatchEventType.SoldierKilled:
                    Spawn((SoldierType)e.B == SoldierType.IceGolem ? "fx_golem_shatter" : "fx_unit_poof", BoardView.ToWorld(e.Pos, 0.4f), Palette.Snow, 6, 0.6f);
                    break;
                case MatchEventType.TowerBuilt:
                case MatchEventType.TowerUpgraded:
                    Spawn("fx_build_snow", BoardView.ToWorld(e.Pos, 0.2f), Palette.Snow, 8, 0.7f);
                    break;
                case MatchEventType.TowerSold:
                    Spawn("fx_sell_coins", BoardView.ToWorld(e.Pos, 0.4f), Palette.Gold, 6, 0.6f);
                    break;
                case MatchEventType.SoldierLeaked:
                    Spawn("fx_core_hit", BoardView.ToWorld(View.Bound.Layout.Core.x, View.Bound.Layout.Core.y, 0.8f), Palette.Danger, 10, 0.8f);
                    break;
            }
        }

        private void Spawn(string key, Vector3 pos, Color color, int fallbackCount, float life)
        {
            var prefab = Catalog != null ? Catalog.Get(key) : null;
            if (prefab != null)
            {
                var go = Instantiate(prefab, pos, Quaternion.identity);
                Destroy(go, 3f);
                return;
            }
            for (int i = 0; i < fallbackCount; i++)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(g.GetComponent<Collider>());
                g.transform.position = pos;
                g.transform.localScale = Vector3.one * 0.08f;
                var r = g.GetComponent<Renderer>();
                r.GetPropertyBlock(_mpb); _mpb.SetColor("_BaseColor", color); _mpb.SetColor("_Color", color); r.SetPropertyBlock(_mpb);
                var v = Random.insideUnitSphere * 2.5f; v.y = Mathf.Abs(v.y) + 1.5f;
                _live.Add((g, Time.time + life, v));
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            for (int i = _live.Count - 1; i >= 0; i--)
            {
                var (go, until, vel) = _live[i];
                if (Time.time >= until || go == null) { if (go != null) Destroy(go); _live.RemoveAt(i); continue; }
                vel.y -= 9f * dt;
                go.transform.position += vel * dt;
                go.transform.localScale *= 1f - dt * 1.5f;
                _live[i] = (go, until, vel);
            }
        }
    }
}
