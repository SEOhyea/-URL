using System;
using System.IO;
using UnityEngine;
using UnityEngine.Video;

namespace WinterTD.Game
{
    /// <summary>
    /// Wan2.2 로 만든 컷신 재생: StreamingAssets/Video/{id}.mp4
    /// (intro, victory, defeat). 파일이 없거나 오류면 즉시 건너뛴다. 화면 탭 = 스킵.
    /// </summary>
    public sealed class VideoDirector : MonoBehaviour
    {
        private VideoPlayer _player;
        private Action _onDone;
        public bool IsPlaying => _player != null && _player.isPlaying;

        public void Play(string id, Camera cam, Action onDone)
        {
            _onDone = onDone;
            string path = Path.Combine(Application.streamingAssetsPath, "Video", id + ".mp4");
#if !UNITY_ANDROID || UNITY_EDITOR
            if (!File.Exists(path)) { Finish(); return; }
#endif
            if (_player == null)
            {
                _player = gameObject.AddComponent<VideoPlayer>();
                _player.playOnAwake = false;
                _player.renderMode = VideoRenderMode.CameraNearPlane;
                _player.aspectRatio = VideoAspectRatio.FitOutside;
                _player.audioOutputMode = VideoAudioOutputMode.Direct;
                _player.loopPointReached += _ => Finish();
                _player.errorReceived += (_, msg) => { Debug.LogWarning("video: " + msg); Finish(); };
            }
            _player.targetCamera = cam;
            _player.source = VideoSource.Url;
            _player.url = path;
            _player.Play();
        }

        public void Skip() { if (_player != null && _player.isPlaying) Finish(); }

        private void Finish()
        {
            if (_player != null) _player.Stop();
            var cb = _onDone; _onDone = null;
            cb?.Invoke();
        }
    }
}
