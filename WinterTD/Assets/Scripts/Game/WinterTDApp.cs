using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;
using WinterTD.Core;
using WinterTD.Net;

namespace WinterTD.Game
{
    /// <summary>
    /// 진입점. 빈 씬에 이 컴포넌트 하나만 두면 카메라·조명·UI·보드를 전부 만든다.
    /// (메뉴: Winter TD ▸ Setup Main Scene 이 자동으로 해 준다)
    ///
    /// 흐름: 타이틀 영상 → 메인 메뉴 → [싱글: 봇 수/난이도] or [멀티: 빠른 대전/방 코드 → 로비]
    ///       → 인게임 → 결과(계속 관전 / 메뉴)
    /// </summary>
    public sealed class WinterTDApp : MonoBehaviour
    {
        [Header("에셋 (비어 있어도 기본 도형으로 실행됨)")]
        public ViewCatalog ViewCatalog;
        public AudioCatalog AudioCatalog;
        [Tooltip("한글 폰트 (예: Noto Sans KR, OFL). 비우면 기본 폰트")]
        public Font UiFont;

        [Header("멀티 서버")]
        public string ServerHost = "127.0.0.1";
        public int ServerPort = 7777;

        [Header("연출")]
        public bool PlayIntroVideo = true;

        private CameraRig _rig;
        private BoardView _view;
        private AudioDirector _audio;
        private FxDirector _fx;
        private VideoDirector _video;
        private Canvas _canvas;
        private RectTransform _safe, _screen;

        private LockstepRunner _runner;
        private LocalTurnSource _local;
        private TcpTurnSource _net;
        private GameHud _hud;
        private int _watched;
        private bool _resultShown;
        private readonly List<MatchEvent> _events = new List<MatchEvent>();

        // 싱글 메뉴 선택값
        private int _botCount = 3;
        private BotDifficulty _difficulty = BotDifficulty.Normal;
        private int _roomSize = 4;

        private void Awake()
        {
            Application.targetFrameRate = 60;
            Screen.sleepTimeout = SleepTimeout.NeverSleep;
            Screen.orientation = ScreenOrientation.Portrait;
            if (UiFont != null) Ui.Font = UiFont;

            _rig = CameraRig.Create();
            var light = new GameObject("Sun").AddComponent<Light>();
            light.type = LightType.Directional;
            light.color = Palette.Hex(0xF4F8FF);
            light.intensity = 1.1f;
            light.shadows = LightShadows.Soft;
            light.transform.rotation = Quaternion.Euler(55f, -35f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
            RenderSettings.ambientLight = Palette.Hex(0x7A8FB0);

            _view = new GameObject("BoardView").AddComponent<BoardView>();
            _view.Catalog = ViewCatalog;
            _audio = gameObject.AddComponent<AudioDirector>();
            _audio.Catalog = AudioCatalog;
            _fx = gameObject.AddComponent<FxDirector>();
            _fx.Catalog = ViewCatalog; _fx.View = _view; _fx.Rig = _rig;
            _video = gameObject.AddComponent<VideoDirector>();

            _canvas = Ui.CreateCanvas("UI");
            _safe = Ui.SafeArea(_canvas.transform);
        }

        private void Start()
        {
            if (PlayIntroVideo) _video.Play("intro", _rig.Cam, ShowMainMenu);
            else ShowMainMenu();
        }

        // ───────────────────────── 메뉴 화면 ─────────────────────────
        private RectTransform NewScreen(string name)
        {
            if (_screen != null) Destroy(_screen.gameObject);
            _screen = Ui.Panel(name, _safe, new Color(0.04f, 0.08f, 0.15f, 0.92f)).rectTransform;
            return _screen;
        }

        private void ShowMainMenu()
        {
            Teardown();
            _audio.PlayMusic("bgm_menu");
            var s = NewScreen("MainMenu");
            var title = Ui.Label("Title", s, "WINTER TD", 120, TextAnchor.MiddleCenter, Palette.Ice);
            title.fontStyle = FontStyle.Bold;
            title.rectTransform.Place(0, 0.7f, 1, 0.85f);
            Ui.Label("Sub", s, "얼어붙은 왕국의 탑 전쟁", 40).rectTransform.Place(0, 0.64f, 1, 0.7f);

            ((RectTransform)Ui.Button("Single", s, "싱글 플레이\n<size=28>AI 상대와 대전</size>", ShowSingleMenu, Palette.DeepIce, 52).transform).Place(0.15f, 0.44f, 0.85f, 0.55f);
            ((RectTransform)Ui.Button("Multi", s, "멀티 플레이\n<size=28>최대 8명 · 상대 화면 관전</size>", ShowMultiMenu, Palette.Ember, 52).transform).Place(0.15f, 0.31f, 0.85f, 0.42f);
            ((RectTransform)Ui.Button("HowTo", s, "게임 방법", ShowHowTo, Palette.UiPanel, 40).transform).Place(0.25f, 0.21f, 0.75f, 0.28f);
        }

        private void ShowHowTo()
        {
            var s = NewScreen("HowTo");
            Ui.Label("Body", s,
                "<b>목표</b>  마지막까지 코어(♥)를 지키는 1인이 승리\n\n" +
                "<b>준비 단계</b>  눈밭에 탑을 짓고 강화합니다\n" +
                " · 방어탑: 고드름 탑 / 눈덩이 포대 / 서리 첨탑\n" +
                " · 병영류: 라운드마다 <b>다음 상대</b>에게 병사를 보냅니다\n" +
                " · 수정 광산: 라운드 수입 증가\n\n" +
                "<b>전투 단계</b>  서리 망령과 상대가 보낸 병사가 길을 따라 내려옵니다. 놓친 만큼 코어 체력이 줄어요\n\n" +
                "<b>수입</b>  기본 8G + 이자(10G당 1G, 최대 4) + 처치 보상\n\n" +
                "<b>상대 보기</b>  위쪽 초상화를 탭하거나 좌우로 밀면 다른 플레이어의 전장을 실시간으로 봅니다\n\n" +
                "5라운드마다 <color=#7FD3F7>설인</color>이 나타납니다!",
                34, TextAnchor.UpperLeft).rectTransform.Place(0.07f, 0.15f, 0.93f, 0.92f);
            ((RectTransform)Ui.Button("Back", s, "돌아가기", ShowMainMenu).transform).Place(0.25f, 0.04f, 0.75f, 0.11f);
        }

        private void ShowSingleMenu()
        {
            var s = NewScreen("Single");
            Ui.Label("T", s, "싱글 플레이", 64).rectTransform.Place(0, 0.82f, 1, 0.9f);
            Ui.Label("L1", s, "상대 수", 40).rectTransform.Place(0, 0.72f, 1, 0.77f);
            OptionRow(s, 0.64f, new[] { "1", "3", "5", "7" }, new[] { 1, 3, 5, 7 }, () => _botCount, v => _botCount = v);
            Ui.Label("L2", s, "AI 난이도", 40).rectTransform.Place(0, 0.53f, 1, 0.58f);
            OptionRow(s, 0.45f, new[] { "쉬움", "보통", "어려움" }, new[] { 0, 1, 2 }, () => (int)_difficulty, v => _difficulty = (BotDifficulty)v);
            ((RectTransform)Ui.Button("Start", s, "시작", StartSingle, Palette.Ember, 56).transform).Place(0.2f, 0.25f, 0.8f, 0.34f);
            ((RectTransform)Ui.Button("Back", s, "돌아가기", ShowMainMenu).transform).Place(0.3f, 0.12f, 0.7f, 0.19f);
        }

        private void ShowMultiMenu()
        {
            var s = NewScreen("Multi");
            Ui.Label("T", s, "멀티 플레이", 64).rectTransform.Place(0, 0.82f, 1, 0.9f);
            var name = Ui.Input("Name", s, "닉네임");
            name.text = PlayerPrefs.GetString("wtd_name", "Player" + Random.Range(100, 999));
            ((RectTransform)name.transform).Place(0.15f, 0.72f, 0.85f, 0.78f);
            Ui.Label("L1", s, "방 인원 (빈자리는 AI)", 36).rectTransform.Place(0, 0.64f, 1, 0.69f);
            OptionRow(s, 0.56f, new[] { "2", "4", "8" }, new[] { 2, 4, 8 }, () => _roomSize, v => _roomSize = v);
            var code = Ui.Input("Code", s, "방 코드 (비우면 빠른 대전)");
            ((RectTransform)code.transform).Place(0.15f, 0.44f, 0.85f, 0.5f);
            ((RectTransform)Ui.Button("Go", s, "매칭 시작", () =>
            {
                PlayerPrefs.SetString("wtd_name", name.text);
                StartMulti(name.text, code.text.Trim().ToUpperInvariant());
            }, Palette.Ember, 52).transform).Place(0.2f, 0.28f, 0.8f, 0.37f);
            ((RectTransform)Ui.Button("Back", s, "돌아가기", ShowMainMenu).transform).Place(0.3f, 0.14f, 0.7f, 0.21f);
        }

        private void OptionRow(RectTransform parent, float y, string[] labels, int[] values, System.Func<int> get, System.Action<int> set)
        {
            var buttons = new List<(Button b, int v)>();
            void Paint() { foreach (var (b, v) in buttons) b.GetComponent<Image>().color = v == get() ? Palette.DeepIce : Palette.UiPanel; }
            for (int i = 0; i < labels.Length; i++)
            {
                int v = values[i];
                var b = Ui.Button("Opt" + i, parent, labels[i], () => { set(v); Paint(); });
                float w = 0.7f / labels.Length;
                ((RectTransform)b.transform).Place(0.15f + i * w, y, 0.15f + (i + 1) * w, y + 0.07f, 8);
                buttons.Add((b, v));
            }
            Paint();
        }

        // ───────────────────────── 모드 시작 ─────────────────────────
        private void StartSingle()
        {
            var cfg = new MatchConfig { Seed = (ulong)System.DateTime.UtcNow.Ticks };
            cfg.Players.Add(new PlayerSlot { Name = "나" });
            string[] names = { "서리늑대", "눈보라", "빙하기사", "북극성", "얼음송곳", "설원왕", "오로라" };
            for (int i = 0; i < _botCount; i++)
                cfg.Players.Add(new PlayerSlot { Name = names[i % names.Length], IsBot = true, Difficulty = _difficulty });
            _local = new LocalTurnSource();
            EnterGame(new Match(cfg), 0, _local, single: true);
        }

        private void StartMulti(string playerName, string roomCode)
        {
            var s = NewScreen("Lobby");
            var status = Ui.Label("Status", s, "서버 연결 중…", 44);
            status.rectTransform.Place(0, 0.45f, 1, 0.6f);
            ((RectTransform)Ui.Button("Cancel", s, "취소", ShowMainMenu).transform).Place(0.3f, 0.25f, 0.7f, 0.32f);

            _net = new TcpTurnSource();
            var net = _net;
            var hello = new HelloMsg { Name = playerName, RoomCode = roomCode, RoomSize = (byte)_roomSize };
            Task.Run(() =>
            {
                try { net.Connect(ServerHost, ServerPort, hello); }
                catch (System.Exception e) { net.LastError = e.Message; net.Status = TcpTurnSource.State.Closed; }
            });
            StartCoroutine(LobbyLoop(net, status, roomCode));
        }

        private System.Collections.IEnumerator LobbyLoop(TcpTurnSource net, Text status, string code)
        {
            while (_net == net)
            {
                switch (net.Status)
                {
                    case TcpTurnSource.State.Connecting: status.text = "서버 연결 중…"; break;
                    case TcpTurnSource.State.InLobby:
                        status.text = (string.IsNullOrEmpty(code) ? "빠른 대전" : $"방 코드 <b>{code}</b>") +
                                      $"\n대기 {net.LobbyWaiting}/{net.LobbyNeeded}\n<size=32>{net.LobbySecondsLeft}초 후 빈자리는 AI로 시작</size>";
                        break;
                    case TcpTurnSource.State.InMatch:
                        var st = net.Start;
                        EnterGame(new Match(st.ToConfig()), st.YourIndex, net, single: false);
                        yield break;
                    case TcpTurnSource.State.Closed:
                        status.text = "연결 실패\n<size=30>" + net.LastError + "</size>";
                        yield break;
                }
                yield return null;
            }
        }

        private void EnterGame(Match match, int me, ITurnSource source, bool single)
        {
            if (_screen != null) { Destroy(_screen.gameObject); _screen = null; }
            _runner = new LockstepRunner(match, me, source);
            _watched = me;
            _resultShown = false;
            _view.Bind(match.Players[me].Board);
            _hud = new GameHud(_safe, match, me, single);
            _hud.OnWatch = Watch;
            _hud.Touch.OnTap = OnTap;
            _hud.Touch.OnSwipe = dir => WatchNext(dir);
            _hud.OnBuild = t => { if (_view.Selected.HasValue) { var (x, y) = _view.Selected.Value; _runner.Submit(Command.Build(me, x, y, t)); } };
            _hud.OnUpgrade = () => { if (_view.Selected.HasValue) { var (x, y) = _view.Selected.Value; _runner.Submit(Command.Upgrade(me, x, y)); } };
            _hud.OnSell = () => { if (_view.Selected.HasValue) { var (x, y) = _view.Selected.Value; _runner.Submit(Command.Sell(me, x, y)); _view.Selected = null; } };
            _hud.OnReady = () => _runner.Submit(Command.Ready(me));
            _hud.OnSpeed = () =>
            {
                if (_local == null) return;
                _local.Speed = _local.Speed >= 2 ? 1 : 2;
                _hud.SetSpeedLabel(_local.Speed >= 2 ? "2x" : "1x");
            };
            _hud.OnMenu = ShowPauseMenu;
            _hud.OnLeaveToMenu = ShowMainMenu;
            _audio.PlayMusic("bgm_prep");
            _audio.Play("vo_match_start");
        }

        private void ShowPauseMenu()
        {
            if (_local != null) _local.Paused = true;
            var p = Ui.Panel("Pause", _safe, new Color(0, 0, 0, 0.8f)).rectTransform;
            void Close() { if (_local != null) _local.Paused = false; Destroy(p.gameObject); }
            ((RectTransform)Ui.Button("Resume", p, "계속하기", Close, Palette.DeepIce).transform).Place(0.2f, 0.55f, 0.8f, 0.63f);
            ((RectTransform)Ui.Button("Surrender", p, "항복하고 나가기", () =>
            {
                _runner?.Submit(Command.Surrender(_runner.LocalPlayer));
                Destroy(p.gameObject);
                ShowMainMenu();
            }, Palette.Danger).transform).Place(0.2f, 0.44f, 0.8f, 0.52f);
        }

        private void Teardown()
        {
            if (_hud != null) { _hud.Destroy(); _hud = null; }
            if (_net != null) { _net.Dispose(); _net = null; }
            _local = null;
            _runner = null;
            _view.Bind(null);
        }

        // ───────────────────────── 인게임 ─────────────────────────
        private void Watch(int board)
        {
            if (_runner == null || board < 0 || board >= _runner.Match.Players.Length) return;
            _watched = board;
            _view.Bind(_runner.Match.Players[board].Board);
            _audio.Play("sfx_whoosh");
        }

        private void WatchNext(int dir)
        {
            if (_runner == null) return;
            int n = _runner.Match.Players.Length;
            for (int k = 1; k <= n; k++)
            {
                int i = ((_watched + dir * k) % n + n) % n;
                if (_runner.Match.Players[i].Alive || i == _runner.LocalPlayer) { Watch(i); return; }
            }
        }

        private void OnTap(Vector2 screen)
        {
            if (_video.IsPlaying) { _video.Skip(); return; }
            if (_runner == null || _watched != _runner.LocalPlayer) return;
            if (!_rig.ScreenToBoard(screen, out var w) || !BoardView.WorldToCell(w, out int x, out int y)) { _view.Selected = null; return; }
            if (_runner.Match.Layout.IsPath(x, y)) { _view.Selected = null; return; }
            _view.Selected = _view.Selected.HasValue && _view.Selected.Value == (x, y) ? ((int, int)?)null : (x, y);
            _audio.Play("sfx_ui_select");
        }

        private void Update()
        {
            if (_runner == null) return;
            float dt = Time.unscaledDeltaTime;
            _runner.Update(dt);

            var m = _runner.Match;
            int me = _runner.LocalPlayer;
            _events.Clear();
            m.DrainEvents(_events);
            foreach (var e in _events)
            {
                _audio.OnEvent(e, _watched, me, m);
                _fx.OnEvent(e, _watched, me);
            }

            // 보고 있던 상대가 탈락하면 내 보드로 복귀
            if (_watched != me && !m.Players[_watched].Alive) Watch(me);

            _view.Sync(m, dt);
            _hud.Refresh(m, me, _watched, _view.Selected);

            var mine = m.Players[me];
            if (!_resultShown && (mine.Placement > 0 || m.Phase == MatchPhase.GameOver))
            {
                _resultShown = true;
                int placement = mine.Placement > 0 ? mine.Placement : 1;
                _hud.ShowResult(placement, m.Players.Length);
                if (m.Phase == MatchPhase.GameOver || placement > 1)
                    _video.Play(placement == 1 ? "victory" : "defeat", _rig.Cam, () => { });
            }

            if (_net != null && _net.DesyncTurn >= 0)
            {
                Debug.LogError($"[WinterTD] desync detected at turn {_net.DesyncTurn}");
                _net.DesyncTurn = -1;
            }
        }

        private void OnApplicationPause(bool paused)
        {
            // 싱글은 앱이 백그라운드로 가면 자동 일시정지. 멀티는 서버가 계속 진행 → 복귀 시 따라잡기(턴 몰아 처리)
            if (_local != null && paused && !_local.Paused) ShowPauseMenu();
        }

        private void OnDestroy() { _net?.Dispose(); }
    }
}
