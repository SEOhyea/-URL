using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using WinterTD.Core;
using WinterTD.Net;

namespace WinterTD.Game
{
    /// <summary>
    /// 인게임 HUD (세로 화면).
    ///  ┌ 상대 목록 띠 (TFT 식: 탭하면 그 플레이어 보드를 실시간 관전) ┐
    ///  ├ 내 체력 · 라운드/단계/타이머 · 내 골드                           ┤
    ///  │                    보드 (탭 = 칸 선택, 좌우 스와이프 = 보드 전환)  │
    ///  └ 상황별 패널: 건설 메뉴 / 타워 정보(업그레이드·판매) / 준비 버튼   ┘
    /// </summary>
    public sealed class GameHud
    {
        public Action<int> OnWatch;             // 보드 인덱스
        public Action<TowerType> OnBuild;
        public Action OnUpgrade, OnSell, OnReady, OnSpeed, OnMenu, OnLeaveToMenu;

        private readonly RectTransform _root;
        private readonly List<PlayerChip> _chips = new List<PlayerChip>();
        private readonly Text _hp, _gold, _phase, _watchBanner, _hint, _info;
        private readonly RectTransform _watchBar, _buildPanel, _towerPanel;
        private readonly Button _ready, _speed, _upgrade, _sell, _backToMine;
        private readonly Dictionary<TowerType, Button> _buildButtons = new Dictionary<TowerType, Button>();
        private readonly RectTransform _result;
        private readonly Text _resultText;
        public readonly BoardTouchSurface Touch;

        private sealed class PlayerChip { public Button Button; public Image Frame; public Text Name, Hp; public RectTransform Bar; public Text Tag; }

        public GameHud(Transform safeArea, Match match, int me, bool single)
        {
            _root = Ui.Rect("Hud", safeArea);

            // 터치 판 (맨 뒤)
            var touchImg = Ui.Panel("TouchSurface", _root, new Color(0, 0, 0, 0));
            Touch = touchImg.gameObject.AddComponent<BoardTouchSurface>();

            // ── 상단: 상대 목록 ──
            var strip = Ui.Panel("PlayerStrip", _root, Palette.UiBg).rectTransform.Place(0, 0.91f, 1, 1);
            int n = match.Players.Length;
            for (int i = 0; i < n; i++)
            {
                int idx = i;
                float x0 = i / (float)n, x1 = (i + 1) / (float)n;
                var b = Ui.Button("Chip" + i, strip, "", () => OnWatch?.Invoke(idx), Palette.UiPanel, 26);
                ((RectTransform)b.transform).Place(x0, 0, x1, 1, 4);
                b.GetComponentInChildren<Text>().text = "";
                var chip = new PlayerChip { Button = b, Frame = b.GetComponent<Image>() };
                var stripe = Ui.Panel("Color", b.transform, Palette.Players[i % Palette.Players.Length]);
                stripe.raycastTarget = false;
                stripe.rectTransform.Place(0, 0.9f, 1, 1);
                chip.Name = Ui.Label("Name", b.transform, match.Players[i].Name, n > 6 ? 22 : 26);
                chip.Name.rectTransform.Place(0, 0.52f, 1, 0.9f);
                chip.Bar = Ui.Bar("Hp", b.transform, new Color(0, 0, 0, 0.5f), Palette.Danger);
                ((RectTransform)chip.Bar.parent).Place(0.08f, 0.32f, 0.92f, 0.46f);
                chip.Hp = Ui.Label("HpText", b.transform, "100", 24);
                chip.Hp.rectTransform.Place(0, 0.0f, 1, 0.32f);
                chip.Tag = Ui.Label("Tag", b.transform, "", 20, TextAnchor.MiddleCenter, Palette.Gold);
                chip.Tag.rectTransform.Place(0, -0.35f, 1, 0.0f);
                _chips.Add(chip);
            }

            // ── 상단 2행: 내 상태 ──
            var status = Ui.Panel("Status", _root, new Color(0, 0, 0, 0.35f)).rectTransform.Place(0, 0.85f, 1, 0.91f);
            _hp = Ui.Label("MyHp", status, "", 40, TextAnchor.MiddleLeft, Palette.Danger);
            _hp.rectTransform.Place(0.03f, 0, 0.3f, 1);
            _phase = Ui.Label("Phase", status, "", 36);
            _phase.rectTransform.Place(0.28f, 0, 0.72f, 1);
            _gold = Ui.Label("MyGold", status, "", 40, TextAnchor.MiddleRight, Palette.Gold);
            _gold.rectTransform.Place(0.7f, 0, 0.97f, 1);
            var menu = Ui.Button("Menu", status, "≡", () => OnMenu?.Invoke(), new Color(0, 0, 0, 0), 44);
            ((RectTransform)menu.transform).Place(0.92f, -1.1f, 1f, -0.05f);

            // ── 관전 배너 ──
            _watchBar = Ui.Panel("WatchBar", _root, new Color(0.35f, 0.25f, 0.65f, 0.85f)).rectTransform.Place(0.05f, 0.79f, 0.95f, 0.84f);
            _watchBanner = Ui.Label("Text", _watchBar, "", 30, TextAnchor.MiddleLeft);
            _watchBanner.rectTransform.Place(0.03f, 0, 0.7f, 1);
            _backToMine = Ui.Button("Back", _watchBar, "내 보드로", () => OnWatch?.Invoke(me), Palette.Ember, 30);
            ((RectTransform)_backToMine.transform).Place(0.7f, 0.08f, 0.98f, 0.92f);

            // ── 하단 패널 ──
            var bottom = Ui.Panel("Bottom", _root, Palette.UiBg).rectTransform.Place(0, 0, 1, 0.2f);
            _hint = Ui.Label("Hint", bottom, "", 32);
            _hint.rectTransform.Place(0.03f, 0.55f, 0.97f, 0.95f);

            _ready = Ui.Button("Ready", bottom, "준비 완료", () => OnReady?.Invoke(), Palette.Ember, 38);
            ((RectTransform)_ready.transform).Place(0.62f, 0.08f, 0.97f, 0.48f);
            _speed = Ui.Button("Speed", bottom, "1x", () => OnSpeed?.Invoke(), Palette.UiPanel, 36);
            ((RectTransform)_speed.transform).Place(0.03f, 0.08f, 0.25f, 0.48f);
            _speed.gameObject.SetActive(single);

            // 건설 메뉴
            _buildPanel = Ui.Rect("BuildPanel", bottom);
            _buildPanel.gameObject.AddComponent<Image>().color = Palette.UiBg;
            var order = new[] { TowerType.IcicleTower, TowerType.SnowMortar, TowerType.FrostSpire, TowerType.CrystalMine, TowerType.Barracks, TowerType.SledLodge, TowerType.GolemForge };
            for (int i = 0; i < order.Length; i++)
            {
                var t = order[i];
                var def = Database.Tower(t);
                int row = i < 4 ? 1 : 0, col = i < 4 ? i : i - 4;
                float cols = i < 4 ? 4f : 3f;
                var b = Ui.Button("Build_" + def.Id, _buildPanel, $"{def.NameKo}\n<color=#FFC845>{def.Cost[0]}G</color>", () => OnBuild?.Invoke(t), Color.Lerp(Palette.UiPanel, Palette.Tower(t), 0.35f), 28);
                ((RectTransform)b.transform).Place(col / cols, row * 0.5f, (col + 1) / cols, row * 0.5f + 0.5f, 6);
                _buildButtons[t] = b;
            }

            // 타워 정보
            _towerPanel = Ui.Rect("TowerPanel", bottom);
            _towerPanel.gameObject.AddComponent<Image>().color = Palette.UiBg;
            _info = Ui.Label("Info", _towerPanel, "", 30, TextAnchor.UpperLeft);
            _info.rectTransform.Place(0.03f, 0.05f, 0.6f, 0.95f);
            _upgrade = Ui.Button("Upgrade", _towerPanel, "", () => OnUpgrade?.Invoke(), Palette.DeepIce, 30);
            ((RectTransform)_upgrade.transform).Place(0.62f, 0.52f, 0.97f, 0.95f);
            _sell = Ui.Button("Sell", _towerPanel, "", () => OnSell?.Invoke(), Palette.UiPanel, 30);
            ((RectTransform)_sell.transform).Place(0.62f, 0.05f, 0.97f, 0.48f);

            // 결과
            _result = Ui.Panel("Result", _root, new Color(0, 0, 0, 0.75f)).rectTransform;
            _resultText = Ui.Label("Text", _result, "", 72);
            _resultText.rectTransform.Place(0.1f, 0.5f, 0.9f, 0.8f);
            var cont = Ui.Button("Spectate", _result, "계속 관전", () => _result.gameObject.SetActive(false), Palette.UiPanel);
            ((RectTransform)cont.transform).Place(0.2f, 0.36f, 0.8f, 0.44f);
            var leave = Ui.Button("Leave", _result, "메인 메뉴", () => OnLeaveToMenu?.Invoke(), Palette.Ember);
            ((RectTransform)leave.transform).Place(0.2f, 0.25f, 0.8f, 0.33f);
            _result.gameObject.SetActive(false);
        }

        public void Destroy() { if (_root != null) UnityEngine.Object.Destroy(_root.gameObject); }

        public void ShowResult(int placement, int total)
        {
            _result.gameObject.SetActive(true);
            _resultText.text = placement == 1 ? "<color=#FFC845>승리!</color>\n1위" : $"{placement}위\n<size=40>/ {total}명</size>";
        }

        public void SetSpeedLabel(string s) => _speed.SetText(s);

        public void Refresh(Match m, int me, int watched, (int x, int y)? selected)
        {
            var my = m.Players[me];
            var wp = m.Players[watched];

            for (int i = 0; i < _chips.Count; i++)
            {
                var p = m.Players[i];
                var c = _chips[i];
                c.Hp.text = p.Alive ? p.Hp.ToString() : $"#{p.Placement}";
                Ui.SetBar(c.Bar, p.Hp / (float)GameRules.StartHp);
                c.Frame.color = i == watched ? Color.Lerp(Palette.UiPanel, Color.white, 0.35f) : p.Alive ? Palette.UiPanel : new Color(0.2f, 0.2f, 0.2f, 0.8f);
                string tag = "";
                if (m.Phase == MatchPhase.Battle || m.Phase == MatchPhase.RoundEnd)
                {
                    if (my.ReceivingFrom == i) tag = "▼공격 중";
                    else if (my.SendingTo == i) tag = "▲내 병사";
                }
                if (i == me) tag = string.IsNullOrEmpty(tag) ? "나" : tag;
                c.Tag.text = tag;
            }

            _hp.text = $"♥ {my.Hp}";
            _gold.text = $"{my.Gold} G";
            int sec = Mathf.CeilToInt(m.PhaseTicksLeft / (float)GameRules.TicksPerSecond);
            string phase = m.Phase switch
            {
                MatchPhase.Prep => $"라운드 {m.Round} · 준비 {sec}",
                MatchPhase.Battle => $"라운드 {m.Round} · 전투 {sec}",
                MatchPhase.RoundEnd => $"라운드 {m.Round} · 정산",
                _ => "게임 종료",
            };
            if (GameRules.IsBossRound(m.Round) && m.Phase != MatchPhase.GameOver) phase += "  <color=#7FD3F7>설인</color>";
            _phase.text = phase;

            bool watchingOther = watched != me;
            _watchBar.gameObject.SetActive(watchingOther);
            if (watchingOther)
            {
                string target = wp.ReceivingFrom >= 0 ? $" ← {m.Players[wp.ReceivingFrom].Name}" : "";
                _watchBanner.text = $"관전: {wp.Name}  ♥{wp.Hp}  {wp.Gold}G{target}";
            }

            // 상황별 하단 패널
            Tower sel = null;
            bool canAct = !watchingOther && my.Alive && m.Phase != MatchPhase.GameOver;
            bool emptyBuildable = false;
            if (canAct && selected.HasValue)
            {
                var (x, y) = selected.Value;
                sel = my.Board.TowerAt(x, y);
                emptyBuildable = sel == null && m.Layout.IsBuildable(x, y);
            }
            _buildPanel.gameObject.SetActive(emptyBuildable);
            _towerPanel.gameObject.SetActive(sel != null);
            _ready.gameObject.SetActive(canAct && m.Phase == MatchPhase.Prep && !my.Ready && !emptyBuildable && sel == null);
            _hint.gameObject.SetActive(!emptyBuildable && sel == null);
            _hint.text = !my.Alive ? "탈락했습니다 · 다른 플레이어를 관전할 수 있어요"
                : watchingOther ? "좌우로 밀어 다른 보드 보기"
                : m.Phase == MatchPhase.Prep ? "빈 눈밭을 탭해 건설 · 병영은 다음 상대에게 병사를 보냅니다"
                : "전투 중에도 건설할 수 있어요";

            if (emptyBuildable)
                foreach (var kv in _buildButtons) kv.Value.interactable = my.Gold >= Database.Tower(kv.Key).Cost[0];

            if (sel != null)
            {
                var d = sel.Def;
                int li = sel.LevelIndex;
                string stats = d.Role switch
                {
                    TowerRole.Defense => $"피해 {d.Damage[li]} · 사거리 {d.Range[li]} · 공속 {d.CooldownTicks[li] / (float)GameRules.TicksPerSecond:0.0}s" + (d.SlowPercent[li] > 0 ? $"\n감속 {d.SlowPercent[li]}%" : "") + (d.SplashRadius[li] > Fix.Zero ? $"\n범위 {d.SplashRadius[li]}" : ""),
                    TowerRole.Spawner => $"라운드마다 {Database.Soldier(d.Spawns).NameKo} {d.SpawnCount[li]}명 파견\n체력 +{60 * li}%",
                    _ => $"라운드마다 +{d.Income[li]} G",
                };
                _info.text = $"<b>{d.NameKo}</b>  Lv{sel.Level}\n{stats}";
                int up = m.UpgradeCost(sel);
                _upgrade.gameObject.SetActive(up > 0);
                if (up > 0) { _upgrade.SetText($"강화 <color=#FFC845>{up}G</color>"); _upgrade.interactable = my.Gold >= up; }
                _sell.SetText($"판매 +{m.SellValue(sel)}G");
            }
        }
    }
}
