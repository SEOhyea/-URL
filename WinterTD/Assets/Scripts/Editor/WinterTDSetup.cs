using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using WinterTD.Game;

namespace WinterTD.EditorTools
{
    /// <summary>
    /// 메뉴 Winter TD ▸ ...
    ///  - Setup Main Scene : 빈 씬 + WinterTDApp + 카탈로그 생성, 빌드 설정/세로 화면 지정
    ///  - Rebuild Catalogs : Assets/Art, Assets/Audio 를 파일 이름 규칙으로 스캔해 자동 연결
    ///    (Blender/ACE-Step/Stable Audio/Qwen3-TTS 결과물을 폴더에 넣고 이 메뉴만 누르면 게임에 반영)
    /// </summary>
    public static class WinterTDSetup
    {
        const string CatalogDir = "Assets/WinterTD/Catalogs";
        const string ViewPath = CatalogDir + "/ViewCatalog.asset";
        const string AudioPath = CatalogDir + "/AudioCatalog.asset";
        const string ScenePath = "Assets/Scenes/Main.unity";

        [MenuItem("Winter TD/Setup Main Scene")]
        public static void SetupScene()
        {
            var (view, audio) = RebuildCatalogs();
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var app = new GameObject("WinterTD").AddComponent<WinterTDApp>();
            app.ViewCatalog = view;
            app.AudioCatalog = audio;
            var font = AssetDatabase.FindAssets("t:Font NotoSansKR").Select(AssetDatabase.GUIDToAssetPath).FirstOrDefault();
            if (font != null) app.UiFont = AssetDatabase.LoadAssetAtPath<Font>(font);
            Directory.CreateDirectory("Assets/Scenes");
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

            PlayerSettings.productName = "Winter TD";
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.allowedAutorotateToLandscapeLeft = false;
            PlayerSettings.allowedAutorotateToLandscapeRight = false;
            PlayerSettings.runInBackground = true; // 멀티: 잠깐 백그라운드여도 소켓 유지
            Debug.Log("[WinterTD] Main scene ready. Press Play.");
        }

        [MenuItem("Winter TD/Rebuild Catalogs")]
        public static (ViewCatalog, AudioCatalog) RebuildCatalogs()
        {
            Directory.CreateDirectory(CatalogDir);
            var view = LoadOrCreate<ViewCatalog>(ViewPath);
            var audio = LoadOrCreate<AudioCatalog>(AudioPath);

            // 모델: Assets/Art/Models/wtd_{id}.fbx  (예: wtd_icicle_tower_lv2.fbx, wtd_yeti.fbx)
            // 이펙트 프리팹: Assets/Art/FX/fx_*.prefab
            int models = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:GameObject", new[] { "Assets/Art" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var name = Path.GetFileNameWithoutExtension(path);
                if (name.StartsWith("wtd_")) name = name.Substring(4);
                var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (go == null) continue;
                view.Set(name, go);
                models++;
            }

            // 오디오: Assets/Audio/**/{id}.wav 또는 {id}_01.wav, {id}_02.wav … (변형 여러 개 → 랜덤 재생)
            var groups = new Dictionary<string, List<AudioClip>>();
            foreach (var guid in AssetDatabase.FindAssets("t:AudioClip", new[] { "Assets/Audio" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var name = Path.GetFileNameWithoutExtension(path);
                var key = System.Text.RegularExpressions.Regex.Replace(name, @"_\d{2}$", "");
                if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<AudioClip>();
                list.Add(AssetDatabase.LoadAssetAtPath<AudioClip>(path));
            }
            foreach (var kv in groups)
                audio.Set(kv.Key, kv.Value.ToArray(), kv.Key.StartsWith("bgm_") ? 0.8f : 1f);

            EditorUtility.SetDirty(view);
            EditorUtility.SetDirty(audio);
            AssetDatabase.SaveAssets();
            Debug.Log($"[WinterTD] catalogs: {models} models/prefabs, {groups.Count} audio keys");
            return (view, audio);
        }

        static T LoadOrCreate<T>(string path) where T : ScriptableObject
        {
            var a = AssetDatabase.LoadAssetAtPath<T>(path);
            if (a != null) return a;
            a = ScriptableObject.CreateInstance<T>();
            AssetDatabase.CreateAsset(a, path);
            return a;
        }
    }

    /// <summary>Blender FBX 기본 임포트 설정: 스케일 1, 애니메이션 루프, 카메라/조명 제외</summary>
    public sealed class WinterTDModelImporter : AssetPostprocessor
    {
        void OnPreprocessModel()
        {
            if (!assetPath.StartsWith("Assets/Art/Models")) return;
            var mi = (ModelImporter)assetImporter;
            mi.globalScale = 1f;
            mi.useFileScale = true;
            mi.bakeAxisConversion = true;
            mi.importCameras = false;
            mi.importLights = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportViaMaterialDescription;
        }

        void OnPreprocessAudio()
        {
            if (!assetPath.StartsWith("Assets/Audio")) return;
            var ai = (AudioImporter)assetImporter;
            var s = ai.defaultSampleSettings;
            bool music = Path.GetFileName(assetPath).StartsWith("bgm_");
            s.loadType = music ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = music ? 0.6f : 0.7f;
            ai.defaultSampleSettings = s;
            ai.forceToMono = !music;
        }
    }
}
