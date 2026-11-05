using System.Collections.Generic;
using UnityEngine;
using WinterTD.Core;

namespace WinterTD.Game
{
    /// <summary>
    /// 이벤트 → 사운드 키 매핑. 클립이 없으면 조용히 무시하므로 에셋이 덜 만들어져도 안전.
    /// 음악(ACE-Step)은 두 AudioSource 로 크로스페이드, 효과음(Stable Audio)·보이스(Qwen3-TTS)는 풀링.
    /// </summary>
    public sealed class AudioDirector : MonoBehaviour
    {
        public static AudioDirector Instance { get; private set; }
        public AudioCatalog Catalog;
        [Range(0, 1)] public float MusicVolume = 0.6f, SfxVolume = 0.9f, VoiceVolume = 1f;

        private AudioSource _musicA, _musicB, _voice;
        private readonly List<AudioSource> _sfx = new List<AudioSource>();
        private readonly Dictionary<string, float> _lastPlayed = new Dictionary<string, float>();
        private string _currentMusic;
        private float _fade = 1f;

        private void Awake()
        {
            Instance = this;
            _musicA = NewSource(true); _musicB = NewSource(true); _voice = NewSource(false);
            for (int i = 0; i < 12; i++) _sfx.Add(NewSource(false));
            MusicVolume = PlayerPrefs.GetFloat("wtd_music", MusicVolume);
            SfxVolume = PlayerPrefs.GetFloat("wtd_sfx", SfxVolume);
        }

        private AudioSource NewSource(bool loop)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false; s.loop = loop; s.spatialBlend = 0f;
            return s;
        }

        private void Update()
        {
            if (_fade < 1f)
            {
                _fade = Mathf.Min(1f, _fade + Time.unscaledDeltaTime / 1.5f);
                _musicA.volume = MusicVolume * _fade * Vol(_currentMusic);
                _musicB.volume = MusicVolume * (1f - _fade);
                if (_fade >= 1f) _musicB.Stop();
            }
        }

        private float Vol(string id) { var e = id != null && Catalog != null ? Catalog.Get(id) : null; return e != null ? e.volume : 1f; }

        public void PlayMusic(string id)
        {
            if (id == _currentMusic || Catalog == null) return;
            var e = Catalog.Get(id);
            if (e == null || e.clips == null || e.clips.Length == 0) return;
            (_musicA, _musicB) = (_musicB, _musicA);
            _musicA.clip = e.clips[Random.Range(0, e.clips.Length)];
            _musicA.volume = 0f;
            _musicA.Play();
            _currentMusic = id;
            _fade = 0f;
        }

        public void Play(string id, float volumeScale = 1f)
        {
            if (Catalog == null) return;
            var e = Catalog.Get(id);
            if (e == null || e.clips == null || e.clips.Length == 0) return;
            float now = Time.unscaledTime;
            if (_lastPlayed.TryGetValue(id, out var last) && now - last < e.minInterval) return;
            _lastPlayed[id] = now;
            var clip = e.clips[Random.Range(0, e.clips.Length)];
            if (id.StartsWith("vo_"))
            {
                _voice.Stop();
                _voice.clip = clip;
                _voice.volume = VoiceVolume * e.volume;
                _voice.Play();
                return;
            }
            AudioSource src = null;
            foreach (var s in _sfx) if (!s.isPlaying) { src = s; break; }
            if (src == null) return; // 동시 발음 수 제한
            src.pitch = Random.Range(0.94f, 1.06f); // 반복감 줄이기
            src.PlayOneShot(clip, SfxVolume * e.volume * volumeScale);
        }

        /// <summary>보고 있는 보드의 이벤트만 소리를 낸다 (예외: 내 코어 피격, 게임 흐름)</summary>
        public void OnEvent(MatchEvent e, int watchedBoard, int me, Match m)
        {
            bool watched = e.Board == watchedBoard;
            switch (e.Type)
            {
                case MatchEventType.PhaseChanged:
                    var ph = (MatchPhase)e.A;
                    if (ph == MatchPhase.Prep) { PlayMusic(m.AliveCount <= 3 ? "bgm_final" : "bgm_prep"); }
                    else if (ph == MatchPhase.Battle)
                    {
                        PlayMusic(m.AliveCount <= 3 ? "bgm_final" : "bgm_battle");
                        Play("sfx_horn_battle");
                        Play(GameRules.IsBossRound(m.Round) ? "vo_boss_incoming" : "vo_battle_start");
                    }
                    break;
                case MatchEventType.RoundStarted: Play("sfx_round_chime"); break;
                case MatchEventType.TowerBuilt: if (watched) Play("sfx_build"); break;
                case MatchEventType.TowerUpgraded: if (watched) Play("sfx_upgrade"); break;
                case MatchEventType.TowerSold: if (watched) Play("sfx_sell"); break;
                case MatchEventType.TowerFired:
                    if (!watched) break;
                    var tw = m.Players[e.Board].Board.Towers.Find(t => t.Id == e.A);
                    var tt = tw != null ? tw.Type : TowerType.IcicleTower;
                    Play(tt == TowerType.SnowMortar ? "sfx_mortar_fire" : tt == TowerType.FrostSpire ? "sfx_frost_fire" : "sfx_icicle_fire", 0.6f);
                    break;
                case MatchEventType.SoldierHit:
                    if (watched) Play((TowerType)e.B == TowerType.SnowMortar ? "sfx_snow_impact" : "sfx_ice_hit", 0.5f);
                    break;
                case MatchEventType.SoldierKilled:
                    if (watched) Play((SoldierType)e.B == SoldierType.Yeti ? "sfx_yeti_death" : (SoldierType)e.B == SoldierType.IceGolem ? "sfx_golem_shatter" : "sfx_unit_death", 0.7f);
                    if (watched && e.Board == me && e.Value > 0) Play("sfx_coin", 0.4f);
                    break;
                case MatchEventType.SoldierSpawned:
                    if (watched && (SoldierType)e.B == SoldierType.Yeti) Play("sfx_yeti_roar");
                    break;
                case MatchEventType.CoreDamaged:
                    if (e.Board == me) { Play("sfx_core_hit"); if (e.Value <= 30 && e.Value + e.A > 30) Play("vo_core_critical"); }
                    break;
                case MatchEventType.IncomeGained: if (e.Board == me) Play("sfx_income"); break;
                case MatchEventType.PlayerEliminated:
                    Play(e.Board == me ? "vo_defeat" : "vo_player_eliminated");
                    break;
                case MatchEventType.GameOver:
                    PlayMusic(e.A == me ? "bgm_victory" : "bgm_defeat");
                    if (e.A == me) Play("vo_victory");
                    break;
                case MatchEventType.CommandRejected: if (e.Board == me) Play("sfx_error"); break;
            }
        }
    }
}
