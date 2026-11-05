using UnityEngine;
using WinterTD.Core;

namespace WinterTD.Game
{
    /// <summary>
    /// 탑다운(살짝 기울인) 카메라. 7x11 보드가 세로 화면에 꽉 차도록 자동 맞춤.
    /// 상단 HUD(상대 목록)·하단 건설바 만큼 여백을 둔다.
    /// </summary>
    public sealed class CameraRig : MonoBehaviour
    {
        public Camera Cam;
        public float Tilt = 62f;          // 90 = 완전 수직. 살짝 눕혀서 탑의 높이감이 보이게
        public float TopUiFraction = 0.17f, BottomUiFraction = 0.22f;
        private float _shake;
        private Vector3 _basePos;

        public static CameraRig Create()
        {
            var go = new GameObject("CameraRig");
            var rig = go.AddComponent<CameraRig>();
            var cam = new GameObject("Main Camera").AddComponent<Camera>();
            cam.tag = "MainCamera";
            cam.transform.SetParent(go.transform, false);
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = Palette.Hex(0x0E1A2B);
            cam.fieldOfView = 40f;
            cam.nearClipPlane = 0.3f; cam.farClipPlane = 200f;
            cam.gameObject.AddComponent<AudioListener>();
            rig.Cam = cam;
            return rig;
        }

        private void LateUpdate()
        {
            Fit();
            if (_shake > 0f)
            {
                _shake = Mathf.Max(0f, _shake - Time.unscaledDeltaTime);
                Cam.transform.localPosition = _basePos + Random.insideUnitSphere * (_shake * 0.35f);
            }
        }

        public void Shake(float seconds) => _shake = Mathf.Max(_shake, seconds);

        private void Fit()
        {
            float aspect = Cam.aspect;
            float usable = 1f - TopUiFraction - BottomUiFraction;
            float halfV = Mathf.Tan(Cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
            float halfH = halfV * aspect;
            float w = BoardLayout.Width + 0.8f, h = BoardLayout.Height + 0.8f;
            // 기울어진 보드의 화면상 세로 길이 ≈ h * sin(tilt)
            float distForH = (h * Mathf.Sin(Tilt * Mathf.Deg2Rad) * 0.5f) / (halfV * usable);
            float distForW = (w * 0.5f) / halfH;
            float dist = Mathf.Max(distForH, distForW);
            var rot = Quaternion.Euler(Tilt, 0f, 0f);
            // HUD 비대칭(아래가 더 큼) 보정: 보드 중심을 화면 중앙보다 약간 위로
            float offset = (BottomUiFraction - TopUiFraction) * 0.5f * 2f * halfV * dist;
            var center = new Vector3(0f, 0f, -0.3f);
            _basePos = center - rot * Vector3.forward * dist - rot * Vector3.up * offset;
            Cam.transform.localRotation = rot;
            if (_shake <= 0f) Cam.transform.localPosition = _basePos;
        }

        /// <summary>화면 좌표 → 보드 평면(y=0) 위 월드 좌표</summary>
        public bool ScreenToBoard(Vector2 screen, out Vector3 world)
        {
            var ray = Cam.ScreenPointToRay(screen);
            world = default;
            if (Mathf.Abs(ray.direction.y) < 1e-4f) return false;
            float t = -ray.origin.y / ray.direction.y;
            if (t < 0) return false;
            world = ray.origin + ray.direction * t;
            return true;
        }
    }
}
