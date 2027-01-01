using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEditor.Events;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using Random = UnityEngine.Random;

namespace NeonRunner.Editor
{
    /// <summary>
    /// Kiki Rabbit Runner builder: generates the whole pastel 3D scene, UI, materials,
    /// textures, prefabs and the Animator controller from code, then builds the Android APK.
    /// Version, orientation, keystore and the Kiki asset are injected from environment variables.
    /// </summary>
    public static class NeonRunnerBuilder
    {
        private const string ScenePath = "Assets/Scenes/Main.unity";
        private const string ScenesFolder = "Assets/Scenes";
        private const string PrefabsFolder = "Assets/Prefabs";
        private const string MaterialsFolder = "Assets/Materials";
        private const string TexturesFolder = "Assets/Textures";
        private const string SettingsFolder = "Assets/Settings";
        private const string MeshesFolder = "Assets/Meshes";
        private const string AnimationsFolder = "Assets/Animations";
        private const string FontsFolder = "Assets/Fonts";
        private const string ModelsFolder = "Assets/Models/Characters";

        // v1.1.3: 10 playable characters (Plumberry Plains Vol. 2) fetched into Assets/Models/Characters/<folder>/.
        // The reference safe-top inset (status bar 40dp = 120px at 1080x1920) used by the capture layout.
        private const float SafeTopRef = 120f;

        private const float LaneWidth = 2.1f;
        private const float RoadWidth = 8.4f;
        private const float RoadLength = 240f;
        private const float RoadCenterZ = 105f;
        private const float RoadTileMeters = 8f;
        private const float CurbTileMeters = 4f;
        private const float CameraHeight = 3.5f;
        private const float CameraDistance = 10.5f;
        private const float CameraPitch = 9f;
        private const float CameraFov = 50f;
        private const float SpawnZ = 55f;
        private const float DespawnZ = -10f;
        private const float KikiTargetHeight = 1.85f;

        private static readonly Color32 SkyBlue = new Color32(0x8F, 0xD8, 0xFF, 0xFF);
        private static readonly Color32 Mint = new Color32(0x8F, 0xE3, 0xC8, 0xFF);
        private static readonly Color32 MintLight = new Color32(0xB8, 0xF2, 0xDE, 0xFF);
        private static readonly Color32 MintDark = new Color32(0x6C, 0xD1, 0xB2, 0xFF);
        private static readonly Color32 RibbonPink = new Color32(0xFF, 0x8F, 0xB8, 0xFF);
        private static readonly Color32 RibbonPinkDark = new Color32(0xE8, 0x6A, 0x9A, 0xFF);
        private static readonly Color32 SunnyYellow = new Color32(0xFF, 0xE0, 0x6B, 0xFF);

        private sealed class KikiAssets
        {
            public string id;
            public GameObject prefab;
            public AnimatorController controller;
            public Avatar avatar;
            public AnimationClip idleClip;
            public AnimationClip runClip;
            public AnimationClip painClip;
            public Sprite portrait;
        }

        private sealed class SceneRefs
        {
            public Scene scene;
            public Camera cam;
            public Canvas canvas;
            public GameManager gameManager;
            public PlayerController player;
            public CameraController cameraController;
            public Animator kikiAnimator;
            public Transform kikiRoot;
            public ParticleSystem crashEffect;
            public ParticleSystem dustEffect;
            public MenuController menu;
            public AnimationClip idleClip;
            public AnimationClip runClip;
            public AnimationClip painClip;
        }

        private sealed class UiRefs
        {
            public Canvas canvas;
            public MenuController menu;
            public GameObject hudScores;
            public Text scoreText;
            public Text bestScoreText;
            public Text coinText;
            public Image[] heartIcons;
            public Image feverFill;
            public Text feverText;
            public GameObject jumpHint;
            public Text jumpHintLabel;
            public GameObject readyPanel;
            public GameObject gameOverPanel;
            public GameObject pausePanel;
            public Text finalScoreText;
            public Text finalBestText;
            public Button startButton;
            public Button pauseButton;
            public Button resumeButton;
            public Button restartButton;
            public CanvasGroup bannerGroup;
            public Image bannerPill;
            public Text bannerText;
        }

        // ------------------------------------------------------------------ entry point

        [MenuItem("KikiRunner/Build Android APK")]
        public static void BuildAndroidApk()
        {
            try
            {
                if (!PrepareAndroidSettings())
                {
                    ExitOnlyInBatchMode(1);
                    return;
                }

                EnsureFolder(ScenesFolder);
                EnsureFolder(PrefabsFolder);
                EnsureFolder(MaterialsFolder);
                EnsureFolder(TexturesFolder);
                EnsureFolder(SettingsFolder);
                EnsureFolder(MeshesFolder);
                EnsureFolder(AnimationsFolder);
                EnsureFolder("Assets/Models");
                EnsureFolder(ModelsFolder);

                EnsureUrpPipeline();

                KikiAssets[] characters = ConfigureCharacterAssets();
                if (IsTagReleaseBuild())
                {
                    // seq 640 #4 / v1.1.3: tag releases must never ship the procedural placeholder animal.
                    // All 10 Plumberry characters have to be present.
                    List<string> missing = new List<string>();
                    for (int i = 0; i < characters.Length; i++)
                    {
                        if (characters[i].prefab == null)
                        {
                            missing.Add(CharacterCatalog.All[i].id);
                        }
                    }
                    if (missing.Count > 0)
                    {
                        Debug.LogError("[NeonRunnerBuilder] Tag release build requires all 10 Plumberry characters in " + ModelsFolder
                            + " — missing: " + string.Join(", ", missing.ToArray()) + " — aborting (no placeholder fallback on release).");
                        ExitOnlyInBatchMode(1);
                        return;
                    }
                }
                SceneRefs refs = BuildScene(characters);

                if (!EditorSceneManager.SaveScene(refs.scene, ScenePath))
                {
                    Debug.LogError("[NeonRunnerBuilder] Failed to save scene: " + ScenePath);
                    ExitOnlyInBatchMode(1);
                    return;
                }

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

                // Capture BEFORE BuildPlayer: in batch mode the scene objects can be released by the build, and the
                // capture only mutates the in-memory scene (the scene file was already saved above).
                TryCaptureScreenshots(refs);

                bool built = BuildApk();
                if (!built)
                {
                    ExitOnlyInBatchMode(1);
                    return;
                }
            }
            catch (Exception ex)
            {
                Debug.LogError("[NeonRunnerBuilder] Build failed with exception: " + ex);
                ExitOnlyInBatchMode(1);
            }
        }

        /// <summary>True when this build was started by a version tag push (GITHUB_REF_TYPE=tag / refs/tags/...).</summary>
        private static bool IsTagReleaseBuild()
        {
            string refType = GetEnvOr("GITHUB_REF_TYPE", "");
            string gitRef = GetEnvOr("GITHUB_REF", "");
            if (string.Equals(refType, "tag", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
            return gitRef.StartsWith("refs/tags/", StringComparison.OrdinalIgnoreCase);
        }

        // Review #8: only close the editor process when running in batch mode.
        private static void ExitOnlyInBatchMode(int exitCode)
        {
            if (Application.isBatchMode)
            {
                EditorApplication.Exit(exitCode);
            }
        }

        private static string GetEnvOr(string name, string fallback)
        {
            string value = Environment.GetEnvironmentVariable(name);
            return string.IsNullOrEmpty(value) ? fallback : value.Trim();
        }

        private static string GetCommandLineArg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
            {
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                {
                    return args[i + 1] == null ? "" : args[i + 1].Trim();
                }
            }
            return "";
        }

        // ------------------------------------------------------------------ player settings (review #1, #2 + orientation fix)

        private static bool PrepareAndroidSettings()
        {
            if (EditorUserBuildSettings.activeBuildTarget != BuildTarget.Android)
            {
                EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
            }

            EditorUserBuildSettings.buildAppBundle = false;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, "com.jinisoft.neonrunner");
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.companyName = "JiniSoft";
            PlayerSettings.productName = "Kiki Runner";

            // Review #1: version comes from the Git tag -> build.yml -> game-ci `version`/`androidVersionCode` inputs
            // (arriving as -buildVersion / -androidVersionCode command-line args), with env override for local builds.
            string version = GetEnvOr("APP_VERSION", GetCommandLineArg("-buildVersion"));
            if (string.IsNullOrEmpty(version))
            {
                version = "1.1.3";
            }
            string codeArg = GetEnvOr("APP_VERSION_CODE", GetCommandLineArg("-androidVersionCode"));
            int versionCode;
            if (!int.TryParse(codeArg, out versionCode) || versionCode < 1)
            {
                versionCode = 5;
            }
            PlayerSettings.bundleVersion = version;
            PlayerSettings.Android.bundleVersionCode = versionCode;
            Debug.Log("[NeonRunnerBuilder] Version = " + version + " (" + versionCode + ")");

            // Orientation fix: explicit portrait + no upside-down/landscape autorotate.
            // (ProjectSettings.asset had defaultScreenOrientation: 1 = UIOrientation.PortraitUpsideDown.)
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.Portrait;
            PlayerSettings.allowedAutorotateToPortrait = true;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.allowedAutorotateToLandscapeLeft = false;
            PlayerSettings.allowedAutorotateToLandscapeRight = false;

            // Review #2: fixed release keystore from GitHub Actions secrets via game-ci inputs
            // (passed as -androidKeystoreName/-androidKeystorePass/... CLI args and/or env vars; never committed).
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string keystorePath = GetEnvOr("ANDROID_KEYSTORE_PATH", GetEnvOr("ANDROID_KEYSTORE_NAME", ""));
            if (!string.IsNullOrEmpty(keystorePath) && !Path.IsPathRooted(keystorePath))
            {
                string relative = Path.Combine(projectRoot, keystorePath);
                if (File.Exists(relative))
                {
                    keystorePath = relative;
                }
            }
            string keystorePass = GetEnvOr("ANDROID_KEYSTORE_PASS", "");
            string keyAlias = GetEnvOr("ANDROID_KEY_ALIAS", GetEnvOr("ANDROID_KEYALIAS_NAME", "neonrunner"));
            string keyPass = GetEnvOr("ANDROID_KEY_PASSWORD", GetEnvOr("ANDROID_KEYALIAS_PASS", ""));
            bool hasEnvKeystore = !string.IsNullOrEmpty(keystorePath) && File.Exists(keystorePath)
                && !string.IsNullOrEmpty(keystorePass) && !string.IsNullOrEmpty(keyAlias);
            if (hasEnvKeystore)
            {
                PlayerSettings.Android.useCustomKeystore = true;
                PlayerSettings.Android.keystoreName = keystorePath;
                PlayerSettings.Android.keystorePass = keystorePass;
                PlayerSettings.Android.keyaliasName = keyAlias;
                PlayerSettings.Android.keyaliasPass = string.IsNullOrEmpty(keyPass) ? keystorePass : keyPass;
                Debug.Log("[NeonRunnerBuilder] Release keystore: " + Path.GetFileName(keystorePath) + " (alias=" + keyAlias + ")");
            }
            else if (PlayerSettings.Android.useCustomKeystore && !string.IsNullOrEmpty(PlayerSettings.Android.keystoreName))
            {
                // Already configured by Unity from -androidKeystoreName/... command-line arguments.
                Debug.Log("[NeonRunnerBuilder] Release keystore preconfigured: " + PlayerSettings.Android.keystoreName);
            }
            else
            {
                if (IsTagReleaseBuild())
                {
                    // seq 640 #4: never fall back to debug signing on a tag release.
                    Debug.LogError("[NeonRunnerBuilder] Tag release build requires the release keystore (ANDROID_KEYSTORE_* / secrets) — aborting instead of debug-signing.");
                    return false;
                }
                PlayerSettings.Android.useCustomKeystore = false;
                Debug.LogWarning("[NeonRunnerBuilder] No release keystore provided; falling back to debug signing (local/dev build only).");
            }
            return true;
        }

        // ------------------------------------------------------------------ URP pipeline

        private static void EnsureUrpPipeline()
        {
            string rendererPath = SettingsFolder + "/KikiRunner_Renderer.asset";
            string pipelinePath = SettingsFolder + "/KikiRunner_URP.asset";

            UniversalRendererData rendererData = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(rendererPath);
            if (rendererData == null)
            {
                rendererData = ScriptableObject.CreateInstance<UniversalRendererData>();
                PostProcessData postProcessData = AssetDatabase.LoadAssetAtPath<PostProcessData>(
                    "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset");
                if (postProcessData != null)
                {
                    rendererData.postProcessData = postProcessData;
                }
                AssetDatabase.CreateAsset(rendererData, rendererPath);
                ResourceReloader.ReloadAllNullIn(rendererData, UniversalRenderPipelineAsset.packagePath);
                EditorUtility.SetDirty(rendererData);
            }

            UniversalRenderPipelineAsset urpAsset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(pipelinePath);
            if (urpAsset == null)
            {
                urpAsset = UniversalRenderPipelineAsset.Create(rendererData);
                AssetDatabase.CreateAsset(urpAsset, pipelinePath);
                EditorUtility.SetDirty(urpAsset);
            }

            GraphicsSettings.defaultRenderPipeline = urpAsset;
            QualitySettings.renderPipeline = urpAsset;
            // Real-time shadows (dev-main seq: 618): soft main-light shadow map covering Kiki + obstacles + trees.
            urpAsset.shadowDistance = 62f;
            urpAsset.shadowCascadeCount = 2;
            urpAsset.mainLightShadowmapResolution = 2048;
            EditorUtility.SetDirty(urpAsset);
            AssetDatabase.SaveAssets();
        }

        // ------------------------------------------------------------------ characters (Plumberry Plains Vol. 2, 10 playable)

        /// <summary>Imports every Plumberry character (10) in CharacterCatalog order. Missing models are
        /// reported per character: dev builds fall back to a procedural placeholder, tag releases abort.</summary>
        private static KikiAssets[] ConfigureCharacterAssets()
        {
            KikiAssets[] result = new KikiAssets[CharacterCatalog.Count];
            for (int i = 0; i < CharacterCatalog.Count; i++)
            {
                result[i] = ConfigureOneCharacter(CharacterCatalog.All[i]);
            }
            return result;
        }

        private static KikiAssets ConfigureOneCharacter(CharacterCatalog.Entry entry)
        {
            KikiAssets assets = new KikiAssets();
            assets.id = entry.id;
            string folder = CharacterCatalog.FolderOf(entry.id);
            string dir = ModelsFolder + "/" + folder;
            string basePath = dir + "/" + folder + ".fbx";
            string runPath = dir + "/" + folder + "@run.fbx";
            string idlePath = dir + "/" + folder + "@idle.fbx";
            string painPath = dir + "/" + folder + "@pain.fbx";

            if (!File.Exists(basePath))
            {
                Debug.LogWarning("[NeonRunnerBuilder] Character model not found at " + basePath
                    + " — using a procedural placeholder. Run Tools/fetch_kiki.py to install the real pack.");
                return assets;
            }

            ConfigureKikiImporter(basePath, false, false);
            ExtractCharacterTextures(entry.id, folder, basePath);
            ConfigureKikiImporter(runPath, true, true);
            ConfigureKikiImporter(idlePath, true, true);
            ConfigureKikiImporter(painPath, true, true);

            assets.prefab = AssetDatabase.LoadAssetAtPath<GameObject>(basePath);
            assets.idleClip = LoadFirstClip(idlePath);
            assets.runClip = LoadFirstClip(runPath);
            assets.painClip = LoadFirstClip(painPath);

            UnityEngine.Object[] baseAssets = AssetDatabase.LoadAllAssetsAtPath(basePath);
            for (int i = 0; i < baseAssets.Length; i++)
            {
                Avatar avatar = baseAssets[i] as Avatar;
                if (avatar != null)
                {
                    assets.avatar = avatar;
                    break;
                }
            }
            if (assets.prefab == null)
            {
                Debug.LogError("[NeonRunnerBuilder] Failed to load character prefab at " + basePath);
                return assets;
            }

            string controllerDir = AnimationsFolder + "/Characters";
            EnsureFolder(controllerDir);
            string controllerPath = controllerDir + "/" + entry.id + ".controller";
            if (AssetDatabase.LoadAssetAtPath<AnimatorController>(controllerPath) != null)
            {
                AssetDatabase.DeleteAsset(controllerPath);
            }
            AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(controllerPath);
            AnimatorStateMachine stateMachine = controller.layers[0].stateMachine;
            AnimatorState idleState = null;
            if (assets.idleClip != null)
            {
                idleState = stateMachine.AddState("Idle");
                idleState.motion = assets.idleClip;
            }
            if (assets.runClip != null)
            {
                AnimatorState runState = stateMachine.AddState("Run");
                runState.motion = assets.runClip;
            }
            AnimationClip painClip = assets.painClip != null ? assets.painClip : assets.idleClip;
            if (painClip != null)
            {
                AnimatorState painState = stateMachine.AddState("Pain");
                painState.motion = painClip;
            }
            if (idleState != null)
            {
                stateMachine.defaultState = idleState;
            }
            EditorUtility.SetDirty(controller);
            AssetDatabase.SaveAssets();

            assets.controller = controller;
            assets.portrait = ConfigurePortraitSprite(dir + "/portrait.png");
            Debug.Log("[NeonRunnerBuilder] Character " + entry.id + " (" + folder + ") clips: idle="
                + (assets.idleClip != null ? assets.idleClip.name + " (" + assets.idleClip.length.ToString("F2") + "s)" : "null")
                + ", run=" + (assets.runClip != null ? assets.runClip.name + " (" + assets.runClip.length.ToString("F2") + "s)" : "null")
                + ", pain=" + (assets.painClip != null ? assets.painClip.name : "null")
                + ", portrait=" + (assets.portrait != null ? "ok" : "null"));
            return assets;
        }

        private static readonly Dictionary<string, Dictionary<string, Texture2D>> CharacterTextures = new Dictionary<string, Dictionary<string, Texture2D>>();

        private static string NormalizeTextureKey(string value)
        {
            if (string.IsNullOrEmpty(value))
            {
                return "";
            }
            string lower = value.ToLowerInvariant();
            int dot = lower.LastIndexOf('.');
            if (dot > 0)
            {
                lower = lower.Substring(0, dot);
            }
            return lower.Replace(" ", "").Replace("-", "_");
        }

        /// <summary>Extract one character's embedded FBX textures (critter_body/head/… PNGs) so it is painted, not plain white.</summary>
        private static void ExtractCharacterTextures(string id, string folder, string basePath)
        {
            Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>();
            CharacterTextures[id] = textures;
            string texFolder = ModelsFolder + "/" + folder + "/Textures";
            EnsureFolder(texFolder);
            ModelImporter importer = AssetImporter.GetAtPath(basePath) as ModelImporter;
            if (importer != null)
            {
                try
                {
                    string abs = Path.GetFullPath(Path.Combine(Application.dataPath, "..", texFolder));
                    Directory.CreateDirectory(abs);
                    importer.ExtractTextures(abs);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[NeonRunnerBuilder] ExtractTextures failed for " + id + ": " + ex.Message);
                }
            }
            AssetDatabase.Refresh();
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { texFolder });
            for (int i = 0; i < guids.Length; i++)
            {
                string p = AssetDatabase.GUIDToAssetPath(guids[i]);
                Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
                if (tex != null)
                {
                    textures[NormalizeTextureKey(tex.name)] = tex;
                }
            }
            UnityEngine.Object[] subs = AssetDatabase.LoadAllAssetsAtPath(basePath);
            for (int i = 0; i < subs.Length; i++)
            {
                Texture2D tex = subs[i] as Texture2D;
                if (tex != null)
                {
                    string key = NormalizeTextureKey(tex.name);
                    if (!textures.ContainsKey(key))
                    {
                        textures[key] = tex;
                    }
                }
            }
            Debug.Log("[NeonRunnerBuilder] " + id + " textures: " + string.Join(", ", textures.Keys));
        }

        /// <summary>Imports the pack's previews/&lt;id&gt;.concept.png as a UI Sprite portrait (max 512px).</summary>
        private static Sprite ConfigurePortraitSprite(string portraitPath)
        {
            if (!File.Exists(portraitPath))
            {
                Debug.LogWarning("[NeonRunnerBuilder] Portrait not found: " + portraitPath);
                return null;
            }
            AssetDatabase.ImportAsset(portraitPath, ImportAssetOptions.ForceUpdate);
            TextureImporter importer = AssetImporter.GetAtPath(portraitPath) as TextureImporter;
            if (importer != null)
            {
                importer.textureType = TextureImporterType.Sprite;
                importer.spriteImportMode = SpriteImportMode.Single;
                importer.spritePixelsPerUnit = 100f;
                importer.mipmapEnabled = false;
                importer.alphaIsTransparency = true;
                importer.wrapMode = TextureWrapMode.Clamp;
                importer.filterMode = FilterMode.Bilinear;
                importer.maxTextureSize = 512;
                importer.textureCompression = TextureImporterCompression.Compressed;
                importer.SaveAndReimport();
            }
            return AssetDatabase.LoadAssetAtPath<Sprite>(portraitPath);
        }

        private static void ConfigureKikiImporter(string path, bool animationOnly, bool loop)
        {
            if (!File.Exists(path))
            {
                return;
            }

            AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
            ModelImporter importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null)
            {
                return;
            }

            importer.animationType = ModelImporterAnimationType.Generic;
            importer.importAnimation = animationOnly;
            importer.animationCompression = ModelImporterAnimationCompression.KeyframeReduction;

            if (animationOnly)
            {
                importer.avatarSetup = ModelImporterAvatarSetup.NoAvatar;
                ModelImporterClipAnimation[] clips = importer.defaultClipAnimations;
                if (clips != null && clips.Length > 0)
                {
                    for (int i = 0; i < clips.Length; i++)
                    {
                        clips[i].loopTime = loop;
                        clips[i].loopPose = loop;
                    }
                    importer.clipAnimations = clips;
                }
            }
            else
            {
                importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
            }

            importer.SaveAndReimport();
        }

        private static AnimationClip LoadFirstClip(string assetPath)
        {
            if (!File.Exists(assetPath))
            {
                return null;
            }
            UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(assetPath);
            AnimationClip best = null;
            for (int i = 0; i < assets.Length; i++)
            {
                AnimationClip clip = assets[i] as AnimationClip;
                if (clip == null || clip.length < 0.05f)
                {
                    continue;
                }
                if (!clip.name.StartsWith("__preview__", StringComparison.Ordinal))
                {
                    if (best == null || clip.length > best.length)
                    {
                        best = clip;
                    }
                }
            }
            return best;
        }

        private static Material ConvertCharacterMaterial(string characterId, Material source)
        {
            if (source == null)
            {
                return null;
            }

            Dictionary<string, Texture2D> textures;
            if (!CharacterTextures.TryGetValue(characterId, out textures) || textures == null)
            {
                textures = new Dictionary<string, Texture2D>();
            }

            Texture texture = null;
            if (source.HasProperty("_MainTex"))
            {
                texture = source.GetTexture("_MainTex");
            }
            if (texture == null && source.HasProperty("_BaseMap"))
            {
                texture = source.GetTexture("_BaseMap");
            }
            if (texture == null)
            {
                string key = NormalizeTextureKey(source.name);
                Texture2D found;
                if (textures.TryGetValue(key, out found))
                {
                    texture = found;
                }
                else
                {
                    foreach (KeyValuePair<string, Texture2D> pair in textures)
                    {
                        if (pair.Key.Contains(key) || key.Contains(pair.Key))
                        {
                            texture = pair.Value;
                            break;
                        }
                    }
                }
            }
            Color tint = Color.white;
            if (texture == null && source.HasProperty("_Color"))
            {
                tint = source.GetColor("_Color");
            }

            string safeName = string.IsNullOrEmpty(source.name) ? "part" : source.name.Replace(" ", "_").Replace("(", "").Replace(")", "");
            string characterMatFolder = MaterialsFolder + "/Characters";
            EnsureFolder(characterMatFolder);
            string path = characterMatFolder + "/" + characterId + "_" + safeName + ".mat";
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.shader = shader;
            }
            material.SetTexture("_BaseMap", texture);
            material.SetColor("_BaseColor", texture != null ? Color.white : tint);
            material.SetFloat("_Smoothness", 0.16f);
            material.SetFloat("_Metallic", 0f);
            // Double-sided: the free pack's FBX export has some parts with inverted winding, which back-face culling hides.
            material.SetFloat("_Cull", 0f);
            EditorUtility.SetDirty(material);
            Debug.Log("[NeonRunnerBuilder] " + characterId + " material " + safeName + " texture=" + (texture != null ? texture.name : "null"));
            return material;
        }

        // ------------------------------------------------------------------ material helpers

        private static Material CreateUnlit(string fileName, Color color, Texture texture = null, Vector2? tiling = null)
        {
            string path = MaterialsFolder + "/" + fileName + ".mat";
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
            {
                shader = Shader.Find("Unlit/Color");
            }
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.shader = shader;
            }
            material.SetColor("_BaseColor", color);
            if (texture != null)
            {
                material.SetTexture("_BaseMap", texture);
                material.SetTextureScale("_BaseMap", tiling ?? Vector2.one);
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        private static Material CreateLit(string fileName, Color color, Texture texture = null, Vector2? tiling = null,
            float smoothness = 0.18f, float metallic = 0f, float emission = 0f)
        {
            string path = MaterialsFolder + "/" + fileName + ".mat";
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                shader = Shader.Find("Standard");
            }
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.shader = shader;
            }
            material.SetColor("_BaseColor", color);
            if (texture != null)
            {
                material.SetTexture("_BaseMap", texture);
                material.SetTextureScale("_BaseMap", tiling ?? Vector2.one);
            }
            material.SetFloat("_Smoothness", smoothness);
            material.SetFloat("_Metallic", metallic);
            if (emission > 0f)
            {
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", color * emission);
                material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            }
            else
            {
                material.DisableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", Color.black);
            }
            EditorUtility.SetDirty(material);
            return material;
        }

        // ------------------------------------------------------------------ primitive helpers

        private static GameObject AddPrimitive(Transform parent, PrimitiveType type, string name, Vector3 localPos,
            Vector3 localScale, Material material, bool scenery = false)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            Collider collider = go.GetComponent<Collider>();
            if (collider != null)
            {
                UnityEngine.Object.DestroyImmediate(collider);
            }
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            Renderer renderer = go.GetComponent<Renderer>();
            if (renderer != null && material != null)
            {
                renderer.sharedMaterial = material;
                if (scenery)
                {
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                }
                renderer.receiveShadows = true;
            }
            return go;
        }

        private static GameObject AddSphere(Transform parent, string name, Vector3 localPos, Vector3 localScale, Material material, bool scenery = true)
        {
            return AddPrimitive(parent, PrimitiveType.Sphere, name, localPos, localScale, material, scenery);
        }

        private static GameObject AddBox(Transform parent, string name, Vector3 localPos, Vector3 localScale, Material material, bool scenery = true, Vector3? euler = null)
        {
            GameObject go = AddPrimitive(parent, PrimitiveType.Cube, name, localPos, localScale, material, scenery);
            if (euler.HasValue)
            {
                go.transform.localRotation = Quaternion.Euler(euler.Value);
            }
            return go;
        }

        private static GameObject AddCylinder(Transform parent, string name, Vector3 localPos, Vector3 localScale, Material material, bool scenery = true)
        {
            return AddPrimitive(parent, PrimitiveType.Cylinder, name, localPos, localScale, material, scenery);
        }

        private static Mesh CreateConeMesh()
        {
            string path = MeshesFolder + "/UnitCone.asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                return existing;
            }

            const int segments = 24;
            Mesh mesh = new Mesh();
            mesh.name = "UnitCone";
            Vector3[] vertices = new Vector3[segments + 2];
            Vector2[] uvs = new Vector2[vertices.Length];
            vertices[0] = new Vector3(0f, 1f, 0f); // apex
            uvs[0] = new Vector2(0.5f, 1f);
            for (int i = 0; i < segments; i++)
            {
                float angle = (i / (float)segments) * Mathf.PI * 2f;
                float x = Mathf.Cos(angle) * 0.5f;
                float z = Mathf.Sin(angle) * 0.5f;
                vertices[1 + i] = new Vector3(x, 0f, z);
                uvs[1 + i] = new Vector2(i / (float)segments, 0f);
            }
            int baseCenter = segments + 1;
            vertices[baseCenter] = new Vector3(0f, 0f, 0f);
            uvs[baseCenter] = new Vector2(0.5f, 0.5f);

            int[] triangles = new int[segments * 6];
            int t = 0;
            for (int i = 0; i < segments; i++)
            {
                int current = 1 + i;
                int next = 1 + ((i + 1) % segments);
                // Side (outward); base faces down.
                triangles[t++] = 0;
                triangles[t++] = next;
                triangles[t++] = current;
                triangles[t++] = baseCenter;
                triangles[t++] = current;
                triangles[t++] = next;
            }

            mesh.vertices = vertices;
            mesh.uv = uvs;
            mesh.triangles = triangles;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        private static GameObject CreateConeObject(Transform parent, string name, Vector3 localPos, Vector3 localScale, Material material, bool scenery = true)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localScale = localScale;
            MeshFilter filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = CreateConeMesh();
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            if (scenery)
            {
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
            return go;
        }

        private static Bounds CalculateBounds(GameObject root)
        {
            Renderer[] renderers = root.GetComponentsInChildren<Renderer>(true);
            if (renderers.Length == 0)
            {
                return new Bounds(root.transform.position, Vector3.one);
            }
            Bounds bounds = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
            {
                bounds.Encapsulate(renderers[i].bounds);
            }
            return bounds;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name)
            {
                return root;
            }
            for (int i = 0; i < root.childCount; i++)
            {
                Transform found = FindDeep(root.GetChild(i), name);
                if (found != null)
                {
                    return found;
                }
            }
            return null;
        }

        // ------------------------------------------------------------------ scene

        private static SceneRefs BuildScene(KikiAssets[] characters)
        {
            Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.Linear;
            RenderSettings.fogColor = new Color32(0xCF, 0xEA, 0xFF, 0xFF);
            RenderSettings.fogStartDistance = 70f;
            RenderSettings.fogEndDistance = 235f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.86f, 0.84f, 0.88f, 1f);
            RenderSettings.skybox = null;

            // Sun light
            GameObject lightGo = new GameObject("Directional Light");
            Light directional = lightGo.AddComponent<Light>();
            directional.type = LightType.Directional;
            directional.color = new Color(1f, 0.96f, 0.93f, 1f);
            directional.intensity = 1.15f;
            directional.shadows = LightShadows.Soft;
            directional.shadowStrength = 0.68f;
            lightGo.transform.rotation = Quaternion.Euler(48f, -32f, 0f);

            // Soft fill light from the front (+Z) so Kiki's face / title & game-over front views are
            // nicely lit and the back side of the world is never pitch black.
            GameObject fillGo = new GameObject("Fill Light");
            Light fill = fillGo.AddComponent<Light>();
            fill.type = LightType.Directional;
            fill.color = new Color(1f, 0.90f, 0.95f, 1f);
            fill.intensity = 0.78f;
            fill.shadows = LightShadows.None;
            fillGo.transform.rotation = Quaternion.Euler(26f, 155f, 0f);

            // ---- procedural textures & materials
            Texture2D skyTex = PastelArt.SaveWorldTexture(PastelArt.CreateSkyGradient(), TexturesFolder + "/SkyGradient.png", false);
            Texture2D roadTex = PastelArt.SaveWorldTexture(PastelArt.CreateRoadTexture(), TexturesFolder + "/Road.png", true);
            Texture2D curbTex = PastelArt.SaveWorldTexture(PastelArt.CreateCurbTexture(), TexturesFolder + "/Curb.png", true);
            Texture2D crateTex = PastelArt.SaveWorldTexture(PastelArt.CreateCrateTexture(), TexturesFolder + "/Crate.png", false);
            Texture2D barricadeTex = PastelArt.SaveWorldTexture(PastelArt.CreateBarricadeTexture(), TexturesFolder + "/Barricade.png", false);
            Texture2D sparkleTex = PastelArt.SaveWorldTexture(PastelArt.CreateSparkleTexture(), TexturesFolder + "/Sparkle.png", false);

            Sprite coinIcon = PastelArt.SaveSprite(PastelArt.CreateCoinIcon(), TexturesFolder + "/CoinIcon.png", Vector4.zero);
            Sprite heartIcon = PastelArt.SaveSprite(PastelArt.CreateHeartIcon(), TexturesFolder + "/HeartIcon.png", Vector4.zero);
            Sprite buttonSprite = PastelArt.SaveSprite(PastelArt.CreateRoundedGradientButton(), TexturesFolder + "/ButtonGradient.png", new Vector4(56f, 56f, 56f, 56f));
            Sprite ribbonSprite = PastelArt.SaveSprite(PastelArt.CreateRibbonPill(), TexturesFolder + "/RibbonPill.png", new Vector4(44f, 44f, 44f, 44f));
            Sprite circleSprite = PastelArt.SaveSprite(PastelArt.CreateCircleButton(), TexturesFolder + "/CircleButton.png", Vector4.zero);
            Sprite playSprite = PastelArt.SaveSprite(PastelArt.CreatePlayTriangle(), TexturesFolder + "/PlayTriangle.png", Vector4.zero);
            Sprite cardSprite = PastelArt.SaveSprite(PastelArt.CreateWhiteCard(), TexturesFolder + "/WhiteCard.png", new Vector4(56f, 56f, 56f, 56f));
            Sprite roundSprite = PastelArt.SaveSprite(PastelArt.CreateWhiteRoundRect(), TexturesFolder + "/WhiteRoundRect.png", new Vector4(56f, 56f, 56f, 56f));
            Sprite rainbowSprite = PastelArt.SaveSprite(PastelArt.CreateRainbowBar(), TexturesFolder + "/RainbowBar.png", Vector4.zero);
            Sprite solidCircleSprite = PastelArt.SaveSprite(PastelArt.CreateSolidCircle(), TexturesFolder + "/SolidCircle.png", Vector4.zero);
            Texture2D auraTex = PastelArt.SaveWorldTexture(PastelArt.CreateRainbowAura(), TexturesFolder + "/RainbowAura.png", false);
            PastelArt.SaveSprite(PastelArt.CreateHelpIllustration1(), TexturesFolder + "/Help1.png", Vector4.zero);
            PastelArt.SaveSprite(PastelArt.CreateHelpIllustration2(), TexturesFolder + "/Help2.png", Vector4.zero);
            PastelArt.SaveSprite(PastelArt.CreateHelpIllustration3(), TexturesFolder + "/Help3.png", Vector4.zero);
            PastelArt.SaveSprite(PastelArt.CreateHelpIllustration4(), TexturesFolder + "/Help4.png", Vector4.zero);
            PastelArt.SaveSprite(PastelArt.CreateCharacterPanelBackground(), TexturesFolder + "/CharacterPanelBg.png", Vector4.zero);

            Material matSky = CreateUnlit("SkyGradient", Color.white, skyTex);
            Material matMoon = CreateUnlit("Moon", new Color32(255, 247, 214, 255));
            Material matStar = CreateUnlit("Star", new Color32(255, 255, 255, 255));
            Color32[] confettiColors = new Color32[]
            {
                new Color32(255, 117, 134, 255), new Color32(255, 172, 112, 255), new Color32(255, 226, 110, 255),
                new Color32(152, 233, 162, 255), new Color32(126, 200, 255, 255), new Color32(196, 160, 255, 255)
            };
            Material[] matConfetti = new Material[confettiColors.Length];
            for (int i = 0; i < confettiColors.Length; i++)
            {
                matConfetti[i] = CreateUnlit("Confetti" + i, confettiColors[i]);
            }
            // UVs on the curved road/curb meshes already encode metres/tile, so tiling stays (1,1).
            Material matRoad = CreateLit("Road", Color.white, roadTex, Vector2.one, 0.15f, 0f, 0f);
            Material matCurb = CreateLit("Curb", Color.white, curbTex, Vector2.one, 0.15f, 0f, 0f);
            Material matCrate = CreateLit("Crate", Color.white, crateTex, Vector2.one, 0.12f, 0f, 0f);
            Material matCrateWood = CreateLit("CrateWood", new Color32(228, 176, 108, 255), null, null, 0.12f);
            Material matBarricade = CreateLit("Barricade", Color.white, barricadeTex, Vector2.one, 0.12f, 0f, 0f);
            Material matAura = CreateAuraMaterial("FeverAura", auraTex);

            Material matCloud = CreateUnlit("Cloud", new Color32(255, 255, 255, 255));
            Material matSun = CreateUnlit("Sun", new Color32(255, 244, 190, 255));
            Material matHillA = CreateUnlit("HillA", new Color32(150, 226, 165, 255));
            Material matHillB = CreateUnlit("HillB", new Color32(172, 236, 178, 255));
            Material matGrass = CreateLit("Grass", new Color32(160, 229, 164, 255), null, null, 0.05f);
            Material matTrunk = CreateLit("TreeTrunk", new Color32(155, 107, 75, 255), null, null, 0.1f);
            Material matBlossomA = CreateLit("BlossomPink", new Color32(255, 183, 213, 255), null, null, 0.12f);
            Material matBlossomB = CreateLit("BlossomPinkLight", new Color32(255, 205, 226, 255), null, null, 0.12f);
            Material matFence = CreateLit("FenceWhite", new Color32(255, 252, 250, 255), null, null, 0.12f);
            Material matFlowerPink = CreateLit("FlowerPink", new Color32(255, 143, 184, 255), null, null, 0.12f);
            Material matFlowerYellow = CreateLit("FlowerYellow", new Color32(255, 224, 102, 255), null, null, 0.12f);
            Material matFlowerWhite = CreateLit("FlowerWhite", new Color32(255, 255, 255, 255), null, null, 0.12f);
            Material matFlowerPurple = CreateLit("FlowerPurple", new Color32(206, 170, 255, 255), null, null, 0.12f);
            Material matStem = CreateLit("FlowerStem", new Color32(112, 190, 125, 255), null, null, 0.08f);
            Material matWindmillWall = CreateLit("WindmillWall", new Color32(255, 247, 236, 255), null, null, 0.12f);
            Material matRoofPink = CreateLit("RoofPink", new Color32(255, 158, 199, 255), null, null, 0.2f);
            Material matCastleWall = CreateLit("CastleWall", new Color32(255, 240, 224, 255), null, null, 0.12f);
            Material matCastleRoof = CreateLit("CastleRoof", new Color32(255, 143, 190, 255), null, null, 0.2f);
            Material matGate = CreateLit("CastleGate", new Color32(214, 122, 160, 255), null, null, 0.2f);
            Material matBasket = CreateLit("BalloonBasket", new Color32(176, 122, 84, 255), null, null, 0.1f);
            Material matBalloonPink = CreateLit("BalloonPink", new Color32(255, 159, 195, 255), null, null, 0.25f);
            Material matBalloonMint = CreateLit("BalloonMint", new Color32(156, 239, 217, 255), null, null, 0.25f);
            Material matBalloonYellow = CreateLit("BalloonYellow", new Color32(255, 228, 128, 255), null, null, 0.25f);
            Material matConeBlue = CreateLit("ConeBlue", new Color32(86, 164, 255, 255), null, null, 0.35f, 0f, 0.08f);
            Material matConeBlueDark = CreateLit("ConeBlueDark", new Color32(52, 120, 214, 255), null, null, 0.25f);
            Material matConeWhite = CreateLit("ConeWhite", new Color32(255, 255, 255, 255), null, null, 0.3f);
            Material matLegDark = CreateLit("BarricadeLeg", new Color32(96, 122, 168, 255), null, null, 0.2f);
            Material matGold = CreateLit("CoinGold", new Color32(255, 211, 72, 255), null, null, 0.72f, 0.45f, 0.35f);
            Material matGoldLight = CreateLit("CoinGoldLight", new Color32(255, 242, 176, 255), null, null, 0.78f, 0.35f, 0.45f);

            // ---- sky backdrop, sun, rainbow, clouds, balloons, hills
            GameObject skyQuad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            skyQuad.name = "SkyBackdrop";
            UnityEngine.Object.DestroyImmediate(skyQuad.GetComponent<Collider>());
            skyQuad.transform.position = new Vector3(0f, 42f, 205f);
            skyQuad.transform.localScale = new Vector3(460f, 180f, 1f);
            skyQuad.GetComponent<Renderer>().sharedMaterial = matSky;
            skyQuad.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            skyQuad.GetComponent<Renderer>().receiveShadows = false;

            GameObject sunGo = AddSphere(null, "Sun", new Vector3(-50f, 54f, 188f), new Vector3(15f, 15f, 15f), matSun);
            Renderer sunRenderer = sunGo.GetComponent<Renderer>();

            // v1.1.2 #9: starry-night moon/stars and festival confetti (enabled by StageThemeController).
            GameObject moonGo = AddSphere(null, "Moon", new Vector3(58f, 66f, 190f), new Vector3(11f, 11f, 11f), matMoon);
            moonGo.GetComponent<Renderer>().sharedMaterial = matMoon;
            moonGo.SetActive(false);
            GameObject starsGo = new GameObject("StarField");
            for (int i = 0; i < 26; i++)
            {
                float fx = ((i * 37) % 101) / 100f;
                float fy = ((i * 53 + 17) % 89) / 100f;
                float sx = -110f + fx * 220f;
                float sy = 30f + fy * 85f;
                float sz = 190f + (i % 5) * 2f;
                float sSize = 0.8f + (i % 3) * 0.35f;
                AddSphere(starsGo.transform, "Star" + i, new Vector3(sx, sy, sz), new Vector3(sSize, sSize, sSize), matStar);
            }
            starsGo.SetActive(false);
            GameObject confettiGo = new GameObject("FestivalConfetti");
            for (int i = 0; i < 30; i++)
            {
                float fx = ((i * 41 + 7) % 103) / 102f;
                float fy = ((i * 29 + 11) % 97) / 96f;
                float cx = -85f + fx * 170f;
                float cy = 22f + fy * 92f;
                float cz = 178f + (i % 6) * 3f;
                float cSize = 1.1f + (i % 3) * 0.5f;
                AddSphere(confettiGo.transform, "Confetti" + i, new Vector3(cx, cy, cz), new Vector3(cSize, cSize * 0.7f, cSize), matConfetti[i % matConfetti.Length]);
            }
            confettiGo.SetActive(false);

            // Front rainbow (visible while running) + a smaller back rainbow for the title front view.
            GameObject rainbowRootGo = new GameObject("RainbowRoot");
            Transform rainbowRoot = rainbowRootGo.transform;
            CreateRainbow(rainbowRoot, "RainbowFront", 192f, -12f, 47f, 1.35f);
            CreateRainbow(rainbowRoot, "RainbowBack", -96f, 0f, 27f, 1.0f);

            // Second sky backdrop behind Kiki (seen from the front title / game-over camera looking -Z).
            GameObject backSky = GameObject.CreatePrimitive(PrimitiveType.Quad);
            backSky.name = "SkyBackdropBack";
            UnityEngine.Object.DestroyImmediate(backSky.GetComponent<Collider>());
            backSky.transform.position = new Vector3(0f, 30f, -112f);
            backSky.transform.rotation = Quaternion.Euler(0f, 180f, 0f);
            backSky.transform.localScale = new Vector3(300f, 140f, 1f);
            backSky.GetComponent<Renderer>().sharedMaterial = matSky;
            backSky.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            backSky.GetComponent<Renderer>().receiveShadows = false;

            // Clouds (forward + title backdrop) — each one drifts slowly (CloudDrift).
            CreateCloud(new Vector3(-30f, 20f, 78f), 1.0f, matCloud);
            CreateCloud(new Vector3(22f, 23f, 86f), 1.1f, matCloud);
            CreateCloud(new Vector3(-8f, 29f, 120f), 1.45f, matCloud);
            CreateCloud(new Vector3(34f, 31f, 150f), 1.8f, matCloud);
            CreateCloud(new Vector3(-38f, 33f, 155f), 1.7f, matCloud);
            CreateCloud(new Vector3(10f, 24f, 108f), 0.85f, matCloud);
            CreateCloud(new Vector3(38f, 17f, 72f), 0.75f, matCloud);
            CreateCloud(new Vector3(-12f, 14f, -52f), 1.15f, matCloud);
            CreateCloud(new Vector3(15f, 19f, -68f), 1.45f, matCloud);
            CreateCloud(new Vector3(-24f, 24f, -84f), 1.6f, matCloud);

            CreateBalloon(new Vector3(-21f, 19f, 86f), matBalloonPink, 1.0f);
            CreateBalloon(new Vector3(23f, 23f, 102f), matBalloonMint, 1.1f);
            CreateBalloon(new Vector3(1f, 28f, 132f), matBalloonYellow, 1.25f);

            // rolling hills (far)
            AddSphere(null, "HillLeftFar", new Vector3(-42f, -9f, 70f), new Vector3(62f, 26f, 46f), matHillA);
            AddSphere(null, "HillRightFar", new Vector3(46f, -10f, 72f), new Vector3(66f, 28f, 48f), matHillB);
            AddSphere(null, "HillLeftBack", new Vector3(-58f, -8f, 125f), new Vector3(80f, 30f, 55f), matHillB);
            AddSphere(null, "HillRightBack", new Vector3(62f, -8f, 128f), new Vector3(86f, 32f, 58f), matHillA);
            AddSphere(null, "HillTitleLeft", new Vector3(-32f, -8f, -62f), new Vector3(58f, 24f, 42f), matHillA);
            AddSphere(null, "HillTitleRight", new Vector3(34f, -9f, -68f), new Vector3(62f, 26f, 44f), matHillB);

            // ---- curved 3D track (road + curbs + meadow ground) — see TrackCurve / CurvedGridMesh
            float trackStartZ = -24f;
            float trackEndZ = 228f;
            const int trackSegments = 112;

            GameObject roadGo = CreateCurvedTrackObject("Road", CreateStripMeshAsset("RoadCurved",
                new float[] { -RoadWidth * 0.5f, RoadWidth * 0.5f },
                new float[] { 0f, 0f }, trackStartZ, trackEndZ, trackSegments, RoadTileMeters), matRoad);
            AttachRoadScroller(roadGo, RoadTileMeters);

            GameObject groundGo = CreateCurvedTrackObject("Ground", CreateStripMeshAsset("GroundCurved",
                new float[] { -48f, -RoadWidth * 0.5f, RoadWidth * 0.5f, 48f },
                new float[] { -0.05f, -0.05f, -0.05f, -0.05f }, trackStartZ, trackEndZ, 84, 8f), matGrass);

            GameObject curbLeft = CreateCurvedTrackObject("CurbLeft", CreateStripMeshAsset("CurbLeftCurved",
                new float[] { -RoadWidth * 0.5f - 0.5f, -RoadWidth * 0.5f - 0.5f, -RoadWidth * 0.5f, -RoadWidth * 0.5f },
                new float[] { 0f, 0.09f, 0.09f, 0f }, trackStartZ, trackEndZ, trackSegments, CurbTileMeters), matCurb);
            AttachRoadScroller(curbLeft, CurbTileMeters);

            GameObject curbRight = CreateCurvedTrackObject("CurbRight", CreateStripMeshAsset("CurbRightCurved",
                new float[] { RoadWidth * 0.5f, RoadWidth * 0.5f, RoadWidth * 0.5f + 0.5f, RoadWidth * 0.5f + 0.5f },
                new float[] { 0f, 0.09f, 0.09f, 0f }, trackStartZ, trackEndZ, trackSegments, CurbTileMeters), matCurb);
            AttachRoadScroller(curbRight, CurbTileMeters);

            // ---- castle, windmill, trees, fence, flowers, bushes (all follow TrackCurve)
            // seq 640 #1: near scenery scrolls toward the player and recycles seamlessly; the far castle and
            // windmill drift slowly (parallax factor 0.15) for a gradual horizon shift.
            CreateCastle(matCastleWall, matCastleRoof, matGate);
            CreateWindmill(new Vector3(-12.5f, 0f, 42f), matWindmillWall, matRoofPink, matFence, matCloud);

            float[] treeZ = new float[] { 14f, 22.5f, 31f, 39.5f, 48f, 56.5f, 65f, 73.5f };
            for (int i = 0; i < treeZ.Length; i++)
            {
                CreateBlossomTree(-6.9f, treeZ[i], 1.35f + (i % 2) * 0.12f, matTrunk, matBlossomA, matBlossomB, true);
                CreateBlossomTree(6.9f, treeZ[i] + 4.1f, 1.3f + ((i + 1) % 2) * 0.14f, matTrunk, matBlossomA, matBlossomB, true);
            }
            float[] farTreeZ = new float[] { 18f, 34f, 50f, 66f };
            for (int i = 0; i < farTreeZ.Length; i++)
            {
                CreateBlossomTree(-10.6f, farTreeZ[i], 1.6f, matTrunk, matBlossomB, matBlossomA, true);
                CreateBlossomTree(10.6f, farTreeZ[i] + 5f, 1.6f, matTrunk, matBlossomB, matBlossomA, true);
            }
            // Title backdrop trees behind Kiki (-Z), seen from the front camera (static).
            CreateBlossomTree(-6.9f, -7f, 1.45f, matTrunk, matBlossomA, matBlossomB, false);
            CreateBlossomTree(6.9f, -10f, 1.4f, matTrunk, matBlossomA, matBlossomB, false);
            CreateBlossomTree(-10.4f, -16f, 1.65f, matTrunk, matBlossomB, matBlossomA, false);
            CreateBlossomTree(10.4f, -20f, 1.6f, matTrunk, matBlossomB, matBlossomA, false);

            CreateFence(-4.95f, 7f, 60f, matFence, true);
            CreateFence(4.95f, 7f, 60f, matFence, true);
            CreateFence(-4.95f, -21f, -4f, matFence, false);
            CreateFence(4.95f, -21f, -4f, matFence, false);

            Material[] flowerMats = new Material[] { matFlowerPink, matFlowerYellow, matFlowerWhite, matFlowerPurple };
            for (int i = 0; i < 16; i++)
            {
                float z = 9f + i * 3.3f;
                CreateFlower(-5.35f - (i % 3) * 0.35f, z, flowerMats[i % flowerMats.Length], matStem, matFlowerYellow, true, 7.35f, 52.8f);
                CreateFlower(5.35f + ((i + 1) % 3) * 0.35f, z + 1.4f, flowerMats[(i + 2) % flowerMats.Length], matStem, matFlowerYellow, true, 8.75f, 52.8f);
            }
            for (int i = 0; i < 8; i++)
            {
                float z = -19f + i * 2.6f;
                CreateFlower(-5.35f, z, flowerMats[i % flowerMats.Length], matStem, matFlowerYellow, false, -24f, 26f);
                CreateFlower(5.35f, z + 1.2f, flowerMats[(i + 1) % flowerMats.Length], matStem, matFlowerYellow, false, -24f, 26f);
            }

            // Near-road bushes rushing past for speed cues (seq 618), scrolling + recycling (seq 640 #1).
            for (int i = 0; i < 12; i++)
            {
                float z = 6f + i * 4.7f;
                CreateBush(-6.25f - (i % 2) * 0.35f, z, 1.0f + (i % 3) * 0.12f, matHillA, matHillB, true, 3.65f, 56.4f);
                CreateBush(6.25f + ((i + 1) % 2) * 0.35f, z + 2.1f, 1.0f + ((i + 1) % 3) * 0.1f, matHillB, matHillA, true, 5.75f, 56.4f);
            }
            for (int i = 0; i < 5; i++)
            {
                CreateBush(-6.2f, -18f + i * 3f, 0.95f, matHillA, matHillB, false, -24f, 20f);
                CreateBush(6.2f, -16.5f + i * 3f, 0.95f, matHillB, matHillA, false, -24f, 20f);
            }

            // ---- camera
            GameObject cameraGo = new GameObject("Main Camera");
            cameraGo.tag = "MainCamera";
            cameraGo.transform.position = new Vector3(0f, CameraHeight, -CameraDistance);
            cameraGo.transform.rotation = Quaternion.Euler(CameraPitch, 0f, 0f);

            Camera cam = cameraGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = SkyBlue;
            cam.fieldOfView = CameraFov;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 280f;
            cam.allowHDR = false;
            cam.allowMSAA = true;
            cameraGo.AddComponent<AudioListener>();
            UniversalAdditionalCameraData camData = cameraGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = false;

            // ---- player (v1.1.3: all 10 Plumberry characters under KikiPivot; Kiki active by default)
            GameObject playerGo = new GameObject("Player");
            playerGo.transform.position = Vector3.zero;

            Transform pivot = new GameObject("KikiPivot").transform;
            pivot.SetParent(playerGo.transform, false);

            int characterCount = CharacterCatalog.Count;
            GameObject[] characterModels = new GameObject[characterCount];
            Animator[] characterAnimators = new Animator[characterCount];
            Animator animator = null;
            Transform kikiRoot = pivot;
            for (int ci = 0; ci < characterCount; ci++)
            {
                KikiAssets ch = (characters != null && ci < characters.Length) ? characters[ci] : null;
                string chId = CharacterCatalog.All[ci].id;
                string chFolder = CharacterCatalog.FolderOf(chId);
                if (ch != null && ch.prefab != null)
                {
                    GameObject model = (GameObject)PrefabUtility.InstantiatePrefab(ch.prefab, pivot);
                    model.name = chFolder;
                    model.transform.localPosition = Vector3.zero;
                    // The pack's models already face +Z (front +Z): the title/game-over front camera at +Z sees the face,
                    // and the chase camera behind (-Z) sees the back. Keep the imported upright rotation.
                    model.transform.localScale = Vector3.one;

                    // Fit to target height and sit feet on the road.
                    // NOTE: the FBX's root node carries the pack's cm/100 scale, which we overwrite here, so the
                    // imported prefab can be millimetres tall (~0.005 m). Never clamp the measured height upward.
                    Bounds bounds = CalculateBounds(model);
                    float scale = KikiTargetHeight / Mathf.Max(0.00001f, bounds.size.y);
                    if (float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f || scale > 100000f)
                    {
                        scale = 1f;
                    }
                    model.transform.localScale = Vector3.one * scale;
                    bounds = CalculateBounds(model);
                    model.transform.position += new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z);

                    EnsureCharacterMaterials(chId, model);
                    if (ci == 0)
                    {
                        AttachBackpack(model);
                    }

                    Debug.Log("[NeonRunnerBuilder] Character " + chId + " fit: bounds=" + bounds.size.ToString("F2") + " scale=" + scale.ToString("F3")
                        + " rootPos=" + model.transform.position.ToString("F2") + " renderers=" + model.GetComponentsInChildren<Renderer>(true).Length);

                    Animator modelAnimator = model.GetComponent<Animator>();
                    if (modelAnimator == null)
                    {
                        modelAnimator = model.AddComponent<Animator>();
                    }
                    modelAnimator.runtimeAnimatorController = ch.controller;
                    modelAnimator.avatar = ch.avatar;
                    modelAnimator.applyRootMotion = false;
                    modelAnimator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                    characterModels[ci] = model;
                    characterAnimators[ci] = modelAnimator;
                    if (ci == 0)
                    {
                        animator = modelAnimator;
                        kikiRoot = model.transform;
                    }
                }
                else
                {
                    Debug.LogWarning("[NeonRunnerBuilder] Character " + chId + " model missing — using a procedural placeholder.");
                    GameObject placeholder = BuildPlaceholderRabbit(pivot, chFolder);
                    characterModels[ci] = placeholder;
                    characterAnimators[ci] = null;
                    if (ci == 0)
                    {
                        kikiRoot = placeholder.transform;
                    }
                }
            }
            // Build default: only the first character (Kiki) is visible; PlayerController.ApplyCharacter swaps at runtime.
            for (int ci = 0; ci < characterCount; ci++)
            {
                if (characterModels[ci] != null)
                {
                    characterModels[ci].SetActive(ci == 0);
                }
            }

            // crash particles + coin sparkles + running dust puffs under Kiki's feet
            ParticleSystem crashFx = CreateParticleFx("CrashFX", playerGo.transform, new Vector3(0f, 0.8f, 0f),
                new Color(1f, 0.59f, 0.75f, 1f), 30, 0.55f, 6.5f, 0.17f, sparkleTex, false);
            crashFx.transform.localPosition = new Vector3(0f, 0.8f, 0f);

            GameObject sparkleGo = new GameObject("CoinSparkleFX");
            sparkleGo.transform.position = new Vector3(0f, 1.2f, 4f);
            ParticleSystem coinSparkle = CreateParticleFx("CoinSparkle", sparkleGo.transform, Vector3.zero,
                new Color(1f, 0.93f, 0.59f, 1f), 18, 0.42f, 3.2f, 0.14f, sparkleTex, true);

            ParticleSystem dustFx = CreateDustFx(playerGo.transform, sparkleTex);

            // seq 645 / 841: translucent rainbow aura behind Kiki (fever gauge). The quad sits slightly ahead
            // (+Z = farther from the chase camera) and its material uses renderQueue 2450 (opaque range, ZWrite off),
            // so Kiki and every obstacle drawn later paint over it — it never hides obstacles ahead.
            GameObject auraGo = GameObject.CreatePrimitive(PrimitiveType.Quad);
            auraGo.name = "FeverAura";
            Collider auraCollider = auraGo.GetComponent<Collider>();
            if (auraCollider != null)
            {
                UnityEngine.Object.DestroyImmediate(auraCollider);
            }
            auraGo.transform.SetParent(playerGo.transform, false);
            auraGo.transform.localPosition = new Vector3(0f, 0.95f, 0.35f);
            auraGo.transform.localRotation = Quaternion.identity;
            auraGo.transform.localScale = new Vector3(3.6f, 3.6f, 1f);
            MeshRenderer auraRenderer = auraGo.GetComponent<MeshRenderer>();
            auraRenderer.sharedMaterial = matAura;
            auraRenderer.shadowCastingMode = ShadowCastingMode.Off;
            auraRenderer.receiveShadows = false;

            GameObject cameraControllerGo = cameraGo;
            CameraController cameraController = cameraControllerGo.AddComponent<CameraController>();
            SerializedObject cameraSo = new SerializedObject(cameraController);
            SetObject(cameraSo, "target", playerGo.transform);
            SetFloat(cameraSo, "titleAngle", 28f);
            SetFloat(cameraSo, "titleDistance", 5.4f);
            SetFloat(cameraSo, "titleHeight", 1.55f);
            SetFloat(cameraSo, "titleFov", 42f);
            SetFloat(cameraSo, "gameOverDistance", 4.9f);
            SetFloat(cameraSo, "gameOverHeight", 1.5f);
            SetFloat(cameraSo, "gameOverFov", 41f);
            SetFloat(cameraSo, "chaseDistance", CameraDistance);
            SetFloat(cameraSo, "chaseHeight", CameraHeight);
            SetFloat(cameraSo, "chaseFov", CameraFov);
            SetFloat(cameraSo, "maxFovBoost", 12f);
            SetFloat(cameraSo, "orbitDuration", 1.7f);
            SetFloat(cameraSo, "followXFactor", 0.42f);
            SetFloat(cameraSo, "followLag", 0.16f);
            SetFloat(cameraSo, "laneRollDegrees", 6.5f);
            SetFloat(cameraSo, "bobAmplitude", 0.038f);
            SetFloat(cameraSo, "swayAmplitude", 0.022f);
            SetFloat(cameraSo, "frontLookHeight", 1.25f);
            SetFloat(cameraSo, "chaseLookHeight", 1.84f);
            SetFloat(cameraSo, "chaseLookXFactor", 0.62f);
            SetFloat(cameraSo, "shakeDuration", 0.34f);
            SetFloat(cameraSo, "shakeMagnitude", 0.42f);
            cameraSo.ApplyModifiedPropertiesWithoutUndo();

            PlayerController player = playerGo.AddComponent<PlayerController>();
            SerializedObject playerSo = new SerializedObject(player);
            SetInt(playerSo, "laneCount", 3);
            SetFloat(playerSo, "laneWidth", LaneWidth);
            SetFloat(playerSo, "laneChangeSmooth", 0.11f);
            SetFloat(playerSo, "swipeThreshold", 0.075f);
            SetObject(playerSo, "visualPivot", pivot);
            SetObject(playerSo, "kikiAnimator", animator);
            SetObjectArray(playerSo, "characterModels", characterModels);
            SetObjectArray(playerSo, "characterAnimators", characterAnimators);
            SetFloat(playerSo, "tiltAngle", 18f);
            SetFloat(playerSo, "tiltSmooth", 12f);
            SetFloat(playerSo, "hopHeight", 0.055f);
            SetFloat(playerSo, "hopSpeed", 14f);
            SetFloat(playerSo, "playerHalfWidth", 0.36f);
            SetFloat(playerSo, "playerHalfDepth", 0.35f);
            SetFloat(playerSo, "invulnerableDuration", 1.4f);
            SetObject(playerSo, "crashEffect", crashFx);
            SetObject(playerSo, "dustEffect", dustFx);
            SetObject(playerSo, "cameraController", cameraController);
            SetFloat(playerSo, "jumpVelocity", 10.6f);
            SetFloat(playerSo, "jumpGravity", 30f);
            SetFloat(playerSo, "jumpCooldown", 0.18f);
            SetFloat(playerSo, "swipeUpThreshold", 0.055f);
            playerSo.ApplyModifiedPropertiesWithoutUndo();

            // ---- obstacle & coin prefabs + spawner
            GameObject cratePrefab = CreateCratePrefab(matCrate, matCrateWood);
            GameObject conePrefab = CreateConePrefab(matConeBlue, matConeBlueDark, matConeWhite);
            GameObject barricadePrefab = CreateBarricadePrefab(matBarricade, matLegDark);
            GameObject coinPrefab = CreateCoinPrefab(matGold, matGoldLight);

            GameObject spawnerGo = new GameObject("ObstacleSpawner");
            ObstacleSpawner spawner = spawnerGo.AddComponent<ObstacleSpawner>();
            Transform poolGo = new GameObject("Pool").transform;
            poolGo.SetParent(spawnerGo.transform, false);
            SerializedObject spawnerSo = new SerializedObject(spawner);
            SerializedProperty prefabsProp = spawnerSo.FindProperty("obstaclePrefabs");
            if (prefabsProp != null)
            {
                prefabsProp.arraySize = 3;
                prefabsProp.GetArrayElementAtIndex(0).objectReferenceValue = cratePrefab;
                prefabsProp.GetArrayElementAtIndex(1).objectReferenceValue = conePrefab;
                prefabsProp.GetArrayElementAtIndex(2).objectReferenceValue = barricadePrefab;
            }
            SetObject(spawnerSo, "coinPrefab", coinPrefab);
            SetObject(spawnerSo, "poolParent", poolGo);
            SerializedProperty lanesProp = spawnerSo.FindProperty("lanePositions");
            if (lanesProp != null)
            {
                lanesProp.arraySize = 3;
                lanesProp.GetArrayElementAtIndex(0).floatValue = -LaneWidth;
                lanesProp.GetArrayElementAtIndex(1).floatValue = 0f;
                lanesProp.GetArrayElementAtIndex(2).floatValue = LaneWidth;
            }
            SetFloat(spawnerSo, "spawnZ", SpawnZ);
            SetFloat(spawnerSo, "obstacleY", 0f);
            SetFloat(spawnerSo, "coinY", 0.95f);
            SetFloat(spawnerSo, "despawnZ", DespawnZ);
            SetInt(spawnerSo, "prewarmPerPrefab", 6);
            SetInt(spawnerSo, "coinPoolSize", 36);
            SetFloat(spawnerSo, "baseSpacing", 16f);
            SetFloat(spawnerSo, "minSpacing", 10.5f);
            SetFloat(spawnerSo, "coinLineDistance", 26f);
            SetInt(spawnerSo, "coinLineCount", 5);
            SetFloat(spawnerSo, "coinSpacing", 1.7f);
            spawnerSo.ApplyModifiedPropertiesWithoutUndo();

            // ---- GameManager, SoundFx, UI
            GameObject gameManagerGo = new GameObject("GameManager");
            gameManagerGo.AddComponent<AudioSource>();
            SoundFx soundFx = gameManagerGo.AddComponent<SoundFx>();
            SerializedObject sfxSo = new SerializedObject(soundFx);
            SetFloat(sfxSo, "masterVolume", 0.8f);
            SetFloat(sfxSo, "bgmMasterVolume", 0.55f);
            sfxSo.ApplyModifiedPropertiesWithoutUndo();

            // SoundFx is created after the PlayerController; wire the jump/fever SFX reference now.
            SerializedObject playerSfxSo = new SerializedObject(player);
            SetObject(playerSfxSo, "soundFx", soundFx);
            playerSfxSo.ApplyModifiedPropertiesWithoutUndo();

            GameManager gameManager = gameManagerGo.AddComponent<GameManager>();
            UiRefs ui = BuildUi(gameManager, characters);

            // v1.1.2 #9: stage theme controller (every 10,000 points swaps sky/lights/tints + banner).
            GameObject themeGo = new GameObject("StageThemeController");
            StageThemeController stageTheme = themeGo.AddComponent<StageThemeController>();
            SerializedObject themeSo = new SerializedObject(stageTheme);
            SetObject(themeSo, "targetCamera", cam);
            SetObject(themeSo, "skySourceMaterial", matSky);
            SetObjectArray(themeSo, "skyRenderers", new UnityEngine.Object[] { skyQuad.GetComponent<Renderer>(), backSky.GetComponent<Renderer>() });
            SetObject(themeSo, "sunLight", directional);
            SetObject(themeSo, "fillLight", fill);
            SetObject(themeSo, "sunRenderer", sunRenderer);
            SetObject(themeSo, "moonObject", moonGo);
            SetObject(themeSo, "starsRoot", starsGo);
            SetObject(themeSo, "confettiRoot", confettiGo);
            SetObject(themeSo, "rainbowRoot", rainbowRoot);
            SetObjectArray(themeSo, "roadMaterials", new UnityEngine.Object[] { matRoad, matCurb });
            SetObjectArray(themeSo, "landMaterials", new UnityEngine.Object[] { matGrass, matHillA, matHillB });
            SetObjectArray(themeSo, "treeMaterials", new UnityEngine.Object[] { matBlossomA, matBlossomB, matTrunk });
            SetObjectArray(themeSo, "cloudMaterials", new UnityEngine.Object[] { matCloud });
            SetObject(themeSo, "bannerGroup", ui.bannerGroup);
            SetObject(themeSo, "bannerPill", ui.bannerPill);
            SetObject(themeSo, "bannerText", ui.bannerText);
            themeSo.ApplyModifiedPropertiesWithoutUndo();

            SerializedObject gmSo = new SerializedObject(gameManager);
            SetObject(gmSo, "cameraController", cameraController);
            SetObject(gmSo, "playerController", player);
            SetObject(gmSo, "obstacleSpawner", spawner);
            SetObject(gmSo, "soundFx", soundFx);
            SetObject(gmSo, "stageTheme", stageTheme);
            SetObject(gmSo, "coinSparkleFx", coinSparkle);
            SetObject(gmSo, "feverAuraRenderer", auraRenderer);
            SetObject(gmSo, "feverFill", ui.feverFill);
            SetObject(gmSo, "feverText", ui.feverText);
            SetObject(gmSo, "jumpHint", ui.jumpHint);
            SetObject(gmSo, "jumpHintLabel", ui.jumpHintLabel);
            SetFloat(gmSo, "feverCoinGain", 5.5f);
            SetFloat(gmSo, "feverDodgeGain", 7f);
            SetFloat(gmSo, "feverDuration", 8f);
            SetFloat(gmSo, "feverSpeedBoost", 1.16f);
            SetFloat(gmSo, "feverScoreMultiplier", 2f);
            SetInt(gmSo, "feverCoinBonus", 50);
            SetInt(gmSo, "feverDodgeBonus", 15);
            SetObject(gmSo, "scoreText", ui.scoreText);
            SetObject(gmSo, "bestScoreText", ui.bestScoreText);
            SetObject(gmSo, "coinText", ui.coinText);
            SetObject(gmSo, "hudScores", ui.hudScores);
            SerializedProperty heartsProp = gmSo.FindProperty("heartIcons");
            if (heartsProp != null)
            {
                heartsProp.arraySize = ui.heartIcons.Length;
                for (int i = 0; i < ui.heartIcons.Length; i++)
                {
                    heartsProp.GetArrayElementAtIndex(i).objectReferenceValue = ui.heartIcons[i];
                }
            }
            SetObject(gmSo, "readyPanel", ui.readyPanel);
            SetObject(gmSo, "gameOverPanel", ui.gameOverPanel);
            SetObject(gmSo, "pausePanel", ui.pausePanel);
            SetObject(gmSo, "finalScoreText", ui.finalScoreText);
            SetObject(gmSo, "finalBestText", ui.finalBestText);
            SetObject(gmSo, "startButton", ui.startButton);
            SetObject(gmSo, "pauseButton", ui.pauseButton);
            SetObject(gmSo, "resumeButton", ui.resumeButton);
            SetObject(gmSo, "restartButton", ui.restartButton);
            SetEnum(gmSo, "initialState", (int)GameState.Ready);
            SetFloat(gmSo, "baseSpeed", 13f);
            SetFloat(gmSo, "maxSpeed", 24f);
            SetFloat(gmSo, "speedRampSeconds", 55f);
            SetFloat(gmSo, "scorePerMeter", 1f);
            SetFloat(gmSo, "readyScrollSpeed", 4f);
            SetInt(gmSo, "maxHearts", 3);
            gmSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(gameManager);

            SceneRefs refs = new SceneRefs();
            refs.scene = scene;
            refs.cam = cam;
            refs.canvas = ui.canvas;
            refs.gameManager = gameManager;
            refs.player = player;
            refs.cameraController = cameraController;
            refs.kikiAnimator = animator;
            refs.kikiRoot = kikiRoot;
            refs.crashEffect = crashFx;
            refs.dustEffect = dustFx;
            refs.menu = ui.menu;
            refs.idleClip = characters[0].idleClip;
            refs.runClip = characters[0].runClip;
            refs.painClip = characters[0].painClip;
            return refs;
        }

        // ------------------------------------------------------------------ environment builders

        private static Transform CreateRainbow(Transform parent, string namePrefix, float z, float centerX, float baseRadius, float thickness)
        {
            Color32[] colors = new Color32[]
            {
                new Color32(255, 117, 134, 255), new Color32(255, 172, 112, 255), new Color32(255, 226, 110, 255),
                new Color32(152, 233, 162, 255), new Color32(126, 200, 255, 255), new Color32(196, 160, 255, 255)
            };
            GameObject rootGo = new GameObject(namePrefix + "Root");
            if (parent != null)
            {
                rootGo.transform.SetParent(parent, false);
            }
            for (int i = 0; i < colors.Length; i++)
            {
                float radius = baseRadius - i * 1.15f;
                GameObject arcGo = new GameObject(namePrefix + "Arc" + i);
                arcGo.transform.SetParent(rootGo.transform, false);
                LineRenderer line = arcGo.AddComponent<LineRenderer>();
                const int points = 41;
                line.positionCount = points;
                for (int p = 0; p < points; p++)
                {
                    float angle = Mathf.PI * (p / (float)(points - 1));
                    float x = centerX + Mathf.Cos(angle) * radius;
                    float y = Mathf.Sin(angle) * radius;
                    line.SetPosition(p, new Vector3(x, y, z));
                }
                line.startWidth = thickness;
                line.endWidth = thickness;
                line.numCapVertices = 4;
                line.numCornerVertices = 4;
                line.alignment = LineAlignment.View;
                line.textureMode = LineTextureMode.Stretch;
                line.useWorldSpace = false;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.sharedMaterial = CreateUnlit(namePrefix + "_" + i, colors[i]);
            }
            return rootGo.transform;
        }

        private static void CreateCloud(Vector3 position, float scale, Material material)
        {
            GameObject root = new GameObject("Cloud");
            root.transform.position = position;
            root.transform.localScale = Vector3.one * scale;
            AddSphere(root.transform, "p0", Vector3.zero, new Vector3(4.6f, 2.6f, 2.2f), material);
            AddSphere(root.transform, "p1", new Vector3(-2.7f, -0.35f, 0f), new Vector3(3.0f, 1.9f, 1.9f), material);
            AddSphere(root.transform, "p2", new Vector3(2.9f, -0.25f, 0f), new Vector3(3.2f, 2.1f, 1.9f), material);
            AddSphere(root.transform, "p3", new Vector3(0.5f, 1.35f, 0f), new Vector3(2.4f, 1.8f, 1.7f), material);
            CloudDrift drift = root.AddComponent<CloudDrift>();
            SerializedObject so = new SerializedObject(drift);
            SetFloat(so, "driftRange", 4f + Mathf.Abs(position.x) * 0.06f);
            SetFloat(so, "driftSpeed", 0.16f + Mathf.Abs(position.z) * 0.0012f);
            SetFloat(so, "bobAmplitude", 0.4f);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void CreateBalloon(Vector3 position, Material envelope, float scale)
        {
            Material basket = AssetDatabase.LoadAssetAtPath<Material>(MaterialsFolder + "/BalloonBasket.mat");
            GameObject root = new GameObject("HotAirBalloon");
            root.transform.position = position;
            root.transform.localScale = Vector3.one * scale;
            AddSphere(root.transform, "Envelope", Vector3.zero, new Vector3(4.6f, 5.4f, 4.6f), envelope);
            AddSphere(root.transform, "EnvelopeShine", new Vector3(-0.9f, 0.9f, -1.6f), new Vector3(1.7f, 1.9f, 1.2f), AssetDatabase.LoadAssetAtPath<Material>(MaterialsFolder + "/Cloud.mat"));
            AddBox(root.transform, "Basket", new Vector3(0f, -3.85f, 0f), new Vector3(1.4f, 1.05f, 1.4f), basket);
            AddBox(root.transform, "RopeL", new Vector3(-0.5f, -2.95f, 0f), new Vector3(0.06f, 1.3f, 0.06f), basket);
            AddBox(root.transform, "RopeR", new Vector3(0.5f, -2.95f, 0f), new Vector3(0.06f, 1.3f, 0.06f), basket);
            root.AddComponent<BalloonBobber>();
        }

        private static void AddCurveFollower(GameObject root, Vector3 logicalPosition, bool followCurveYaw = false,
            bool scrollWithWorld = false, float scrollFactor = 1f, float recycleMinZ = -26f, float recycleSpan = 104f)
        {
            CurveFollower follower = root.AddComponent<CurveFollower>();
            SerializedObject so = new SerializedObject(follower);
            SerializedProperty prop = so.FindProperty("logicalPosition");
            if (prop != null)
            {
                prop.vector3Value = logicalPosition;
            }
            SerializedProperty yaw = so.FindProperty("snapYawToCurve");
            if (yaw != null)
            {
                yaw.boolValue = followCurveYaw;
            }
            SerializedProperty scroll = so.FindProperty("scrollWithWorld");
            if (scroll != null)
            {
                scroll.boolValue = scrollWithWorld;
            }
            SerializedProperty factor = so.FindProperty("scrollFactor");
            if (factor != null)
            {
                factor.floatValue = scrollFactor;
            }
            SerializedProperty minZ = so.FindProperty("recycleMinZ");
            if (minZ != null)
            {
                minZ.floatValue = recycleMinZ;
            }
            SerializedProperty span = so.FindProperty("recycleSpan");
            if (span != null)
            {
                span.floatValue = recycleSpan;
            }
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void CreateBlossomTree(float x, float z, float scale, Material trunk, Material pinkA, Material pinkB, bool scroll = true)
        {
            GameObject root = new GameObject("CherryBlossomTree");
            Vector3 logical = new Vector3(x, 0f, z);
            root.transform.position = logical;
            root.transform.localScale = Vector3.one * scale;
            AddCylinder(root.transform, "Trunk", new Vector3(0f, 1.15f, 0f), new Vector3(0.5f, 1.15f, 0.5f), trunk, false);
            AddSphere(root.transform, "CrownA", new Vector3(0f, 3.1f, 0f), new Vector3(2.6f, 2.0f, 2.4f), pinkA, false);
            AddSphere(root.transform, "CrownB", new Vector3(-1.0f, 2.7f, 0.2f), new Vector3(1.7f, 1.5f, 1.6f), pinkB, false);
            AddSphere(root.transform, "CrownC", new Vector3(1.0f, 2.8f, -0.2f), new Vector3(1.8f, 1.5f, 1.6f), pinkA, false);
            AddSphere(root.transform, "CrownD", new Vector3(0.1f, 3.9f, 0f), new Vector3(1.5f, 1.3f, 1.4f), pinkB, false);
            AddCurveFollower(root, logical, false, scroll, 1f, -26f, 104f);
        }

        private static void CreateFence(float x, float zStart, float zEnd, Material white, bool scroll = true)
        {
            float total = zEnd - zStart;
            int segmentCount = Mathf.Max(1, Mathf.RoundToInt(total / 4.2f));
            float step = total / segmentCount;
            for (int s = 0; s < segmentCount; s++)
            {
                float z0 = zStart + s * step;
                float centerZ = z0 + step * 0.5f;
                Vector3 logical = new Vector3(x, 0f, centerZ);
                GameObject seg = new GameObject("FenceSegment");
                seg.transform.position = logical;
                AddBox(seg.transform, "RailTop", new Vector3(0f, 0.56f, 0f), new Vector3(0.06f, 0.09f, step - 0.05f), white, false);
                AddBox(seg.transform, "RailBottom", new Vector3(0f, 0.28f, 0f), new Vector3(0.06f, 0.09f, step - 0.05f), white, false);
                for (int p = 0; p < 4; p++)
                {
                    float localZ = Mathf.Lerp(-step * 0.5f + 0.45f, step * 0.5f - 0.45f, p / 3f);
                    AddBox(seg.transform, "Picket", new Vector3(0f, 0.42f, localZ), new Vector3(0.15f, 0.8f, 0.07f), white, false);
                }
                // Seamless recycling: wrapping by the whole fence length lands on the next free slot.
                AddCurveFollower(seg, logical, false, scroll, 1f, zStart - step * 0.5f, total);
            }
        }

        private static void CreateFlower(float x, float z, Material petal, Material stem, Material center,
            bool scroll = true, float recycleMinZ = -10f, float recycleSpan = 50f)
        {
            GameObject root = new GameObject("Flower");
            Vector3 logical = new Vector3(x, 0f, z);
            root.transform.position = logical;
            AddCylinder(root.transform, "Stem", new Vector3(0f, 0.22f, 0f), new Vector3(0.06f, 0.22f, 0.06f), stem, false);
            AddSphere(root.transform, "Petal", new Vector3(0f, 0.5f, 0f), new Vector3(0.32f, 0.26f, 0.32f), petal, false);
            AddSphere(root.transform, "Center", new Vector3(0f, 0.56f, 0f), new Vector3(0.13f, 0.11f, 0.13f), center, false);
            AddCurveFollower(root, logical, false, scroll, 1f, recycleMinZ, recycleSpan);
        }

        private static void CreateBush(float x, float z, float scale, Material greenA, Material greenB,
            bool scroll = true, float recycleMinZ = -6f, float recycleSpan = 56f)
        {
            GameObject root = new GameObject("Bush");
            Vector3 logical = new Vector3(x, 0f, z);
            root.transform.position = logical;
            root.transform.localScale = Vector3.one * scale;
            AddSphere(root.transform, "Body", new Vector3(0f, 0.34f, 0f), new Vector3(1.05f, 0.72f, 0.95f), greenA, false);
            AddSphere(root.transform, "Top", new Vector3(0.24f, 0.56f, 0.1f), new Vector3(0.66f, 0.52f, 0.62f), greenB, false);
            AddCurveFollower(root, logical, false, scroll, 1f, recycleMinZ, recycleSpan);
        }

        private static void CreateWindmill(Vector3 position, Material wall, Material roof, Material blades, Material hub)
        {
            GameObject root = new GameObject("Windmill");
            root.transform.position = position;
            AddCylinder(root.transform, "Tower", new Vector3(0f, 3.2f, 0f), new Vector3(2.3f, 3.2f, 2.3f), wall, false);
            CreateConeObject(root.transform, "Roof", new Vector3(0f, 6.4f, 0f), new Vector3(2.8f, 1.9f, 2.8f), roof, false);
            Material gateMat = AssetDatabase.LoadAssetAtPath<Material>(MaterialsFolder + "/CastleGate.mat");
            AddBox(root.transform, "Door", new Vector3(0f, 0.9f, -1.12f), new Vector3(0.9f, 1.8f, 0.12f), gateMat, false);
            AddBox(root.transform, "Window", new Vector3(0f, 4.1f, -0.92f), new Vector3(0.6f, 0.6f, 0.12f), gateMat, false);

            Transform hubRoot = new GameObject("Blades").transform;
            hubRoot.SetParent(root.transform, false);
            hubRoot.localPosition = new Vector3(0f, 5.4f, -1.25f);
            hubRoot.localRotation = Quaternion.identity;
            for (int i = 0; i < 4; i++)
            {
                Quaternion rot = Quaternion.Euler(0f, 0f, i * 90f);
                GameObject blade = AddBox(hubRoot, "Blade" + i, rot * new Vector3(0f, 1.45f, 0f), new Vector3(0.34f, 2.9f, 0.09f), blades, false);
                blade.transform.localRotation = rot;
            }
            AddSphere(hubRoot, "Hub", new Vector3(0f, 0f, -0.08f), new Vector3(0.55f, 0.55f, 0.4f), hub, false);
            hubRoot.gameObject.AddComponent<WindmillSpinner>();
            // Far scenery: slow parallax drift (seq 640 #1).
            AddCurveFollower(root, position, true, true, 0.15f, -80f, 260f);
        }

        private static void CreateCastle(Material wall, Material roof, Material gate)
        {
            GameObject root = new GameObject("PinkCastle");
            Vector3 logical = new Vector3(13f, 0f, 120f);
            root.transform.position = logical;
            AddBox(root.transform, "MainWall", new Vector3(0f, 3.6f, 0f), new Vector3(11f, 7.2f, 5f), wall, false);
            AddBox(root.transform, "Gate", new Vector3(0f, 1.6f, -2.56f), new Vector3(2.0f, 3.2f, 0.14f), gate, false);
            AddCylinder(root.transform, "Keep", new Vector3(0f, 6.2f, 0.4f), new Vector3(3.4f, 3.6f, 3.4f), wall, false);
            CreateConeObject(root.transform, "KeepRoof", new Vector3(0f, 9.9f, 0.4f), new Vector3(4.4f, 3.0f, 4.4f), roof, false);

            float[] towerX = new float[] { -5.6f, 5.6f, -5.6f, 5.6f };
            float[] towerZ = new float[] { -1.8f, -1.8f, 1.8f, 1.8f };
            for (int i = 0; i < 4; i++)
            {
                AddCylinder(root.transform, "Tower" + i, new Vector3(towerX[i], 5.2f, towerZ[i]), new Vector3(2.6f, 5.2f, 2.6f), wall, false);
                CreateConeObject(root.transform, "TowerRoof" + i, new Vector3(towerX[i], 11.4f, towerZ[i]), new Vector3(3.3f, 2.8f, 3.3f), roof, false);
            }
            AddCurveFollower(root, logical, true, true, 0.15f, -80f, 260f);
        }

        // ------------------------------------------------------------------ curved track mesh helpers (seq 618)

        private static Mesh CreateStripMeshAsset(string assetName, float[] xs, float[] ys, float zStart, float zEnd,
            int segments, float uvVMetresPerTile)
        {
            string path = MeshesFolder + "/" + assetName + ".asset";
            if (AssetDatabase.LoadAssetAtPath<Mesh>(path) != null)
            {
                AssetDatabase.DeleteAsset(path);
            }
            int cols = xs.Length;
            Vector3[] verts = new Vector3[(segments + 1) * cols];
            Vector2[] uvs = new Vector2[verts.Length];
            for (int s = 0; s <= segments; s++)
            {
                float t = s / (float)segments;
                float z = Mathf.Lerp(zStart, zEnd, t);
                for (int c = 0; c < cols; c++)
                {
                    int idx = s * cols + c;
                    verts[idx] = new Vector3(xs[c], ys[c], z);
                    uvs[idx] = new Vector2(cols == 1 ? 0f : c / (float)(cols - 1), z / uvVMetresPerTile);
                }
            }
            int[] tris = new int[segments * (cols - 1) * 6];
            int ti = 0;
            for (int s = 0; s < segments; s++)
            {
                for (int c = 0; c < cols - 1; c++)
                {
                    int i0 = s * cols + c;
                    int i1 = s * cols + c + 1;
                    int j0 = (s + 1) * cols + c;
                    int j1 = (s + 1) * cols + c + 1;
                    tris[ti++] = i0;
                    tris[ti++] = j0;
                    tris[ti++] = i1;
                    tris[ti++] = j0;
                    tris[ti++] = j1;
                    tris[ti++] = i1;
                }
            }
            Mesh mesh = new Mesh();
            mesh.name = assetName;
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        private static GameObject CreateCurvedTrackObject(string name, Mesh mesh, Material material)
        {
            GameObject go = new GameObject(name);
            MeshFilter filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = true;
            go.AddComponent<CurvedGridMesh>();
            return go;
        }

        /// <summary>Unit quad facing -Z with upright UVs (v=1 at the top) used for the crate face (seq 640 #2).</summary>
        private static Mesh CreateQuadMeshAsset(string assetName)
        {
            string path = MeshesFolder + "/" + assetName + ".asset";
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing != null)
            {
                AssetDatabase.DeleteAsset(path);
            }
            Mesh mesh = new Mesh();
            mesh.name = assetName;
            mesh.vertices = new Vector3[]
            {
                new Vector3(-0.5f, -0.5f, 0f),
                new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f)
            };
            mesh.uv = new Vector2[]
            {
                new Vector2(0f, 0f),
                new Vector2(1f, 0f),
                new Vector2(0f, 1f),
                new Vector2(1f, 1f)
            };
            // Viewed from -Z (camera looking +Z): +X is right, +Y is up -> BL, TL, BR / TL, TR, BR is clockwise.
            mesh.triangles = new int[] { 0, 2, 1, 2, 3, 1 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            AssetDatabase.CreateAsset(mesh, path);
            return mesh;
        }

        private static void AttachRoadScroller(GameObject target, float metresPerTile)
        {
            RoadScroller scroller = target.AddComponent<RoadScroller>();
            SerializedObject so = new SerializedObject(scroller);
            SetFloat(so, "worldLengthPerTile", metresPerTile);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ------------------------------------------------------------------ Kiki materials & accessories

        private static void EnsureCharacterMaterials(string characterId, GameObject model)
        {
            Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Material[] materials = renderers[r].sharedMaterials;
                MeshFilter meshFilter = renderers[r].GetComponent<MeshFilter>();
                SkinnedMeshRenderer skinned = renderers[r] as SkinnedMeshRenderer;
                int verts = meshFilter != null && meshFilter.sharedMesh != null ? meshFilter.sharedMesh.vertexCount
                    : (skinned != null && skinned.sharedMesh != null ? skinned.sharedMesh.vertexCount : -1);
                Debug.Log("[NeonRunnerBuilder] " + characterId + " renderer " + renderers[r].name + " type=" + renderers[r].GetType().Name
                    + " enabled=" + renderers[r].enabled + " bounds=" + renderers[r].bounds.size.ToString("F2")
                    + " localScale=" + renderers[r].transform.lossyScale.ToString("F2") + " verts=" + verts + " mats=" + materials.Length);
                for (int m = 0; m < materials.Length; m++)
                {
                    if (materials[m] != null)
                    {
                        Debug.Log("[NeonRunnerBuilder]   mat " + materials[m].name + " shader=" + (materials[m].shader != null ? materials[m].shader.name : "null"));
                    }
                    materials[m] = ConvertCharacterMaterial(characterId, materials[m]);
                }
                renderers[r].sharedMaterials = materials;
                // Real-time shadows: Kiki casts a crisp shadow onto the pastel road (seq 618).
                renderers[r].shadowCastingMode = ShadowCastingMode.On;
                renderers[r].receiveShadows = true;
                renderers[r].enabled = true;
            }
        }

        private static void AttachBackpack(GameObject kikiModel)
        {
            Transform socket = FindDeep(kikiModel.transform, "socket_back");
            if (socket == null)
            {
                socket = FindDeep(kikiModel.transform, "spine");
            }
            if (socket == null)
            {
                Debug.LogWarning("[NeonRunnerBuilder] socket_back/spine not found on Kiki; attaching backpack to root.");
                socket = kikiModel.transform;
            }

            Material mint = CreateLit("BackpackMint", Mint, null, null, 0.3f);
            Material mintLight = CreateLit("BackpackMintLight", MintLight, null, null, 0.3f);
            Material mintDark = CreateLit("BackpackMintDark", MintDark, null, null, 0.25f);
            Material pink = CreateLit("RibbonPink", RibbonPink, null, null, 0.35f);
            Material pinkDark = CreateLit("RibbonPinkDark", RibbonPinkDark, null, null, 0.3f);
            Material yellow = CreateLit("BackpackButton", SunnyYellow, null, null, 0.4f);

            float worldScale = Mathf.Max(0.0001f, kikiModel.transform.lossyScale.x);

            GameObject pack = new GameObject("MintBackpack");
            pack.transform.SetParent(socket, false);
            // Kiki faces +Z, so her back is -Z: pull the pack behind socket_back.
            pack.transform.position = socket.position + new Vector3(0f, 0.02f, -0.16f);
            pack.transform.rotation = Quaternion.identity;
            pack.transform.localScale = Vector3.one * (1f / worldScale);
            Debug.Log("[NeonRunnerBuilder] Backpack socket=" + socket.name + " socketPos=" + socket.position.ToString("F2")
                + " packPos=" + pack.transform.position.ToString("F2") + " worldScale=" + worldScale.ToString("F1"));

            AddBox(pack.transform, "Body", Vector3.zero, new Vector3(0.50f, 0.50f, 0.24f), mint, false);
            AddBox(pack.transform, "Flap", new Vector3(0f, 0.16f, -0.125f), new Vector3(0.52f, 0.16f, 0.045f), mintLight, false);
            AddBox(pack.transform, "Pocket", new Vector3(0f, -0.12f, -0.13f), new Vector3(0.30f, 0.19f, 0.05f), mintDark, false);
            AddSphere(pack.transform, "ButtonL", new Vector3(-0.09f, 0.045f, -0.152f), new Vector3(0.055f, 0.055f, 0.04f), yellow, false);
            AddSphere(pack.transform, "ButtonR", new Vector3(0.09f, 0.045f, -0.152f), new Vector3(0.055f, 0.055f, 0.04f), yellow, false);

            Transform bow = new GameObject("PinkRibbon").transform;
            bow.SetParent(pack.transform, false);
            bow.localPosition = new Vector3(0f, 0.29f, -0.10f);
            bow.localRotation = Quaternion.identity;
            bow.localScale = Vector3.one;
            AddSphere(bow, "LoopL", new Vector3(-0.12f, 0f, 0f), new Vector3(0.20f, 0.13f, 0.08f), pink, false);
            AddSphere(bow, "LoopR", new Vector3(0.12f, 0f, 0f), new Vector3(0.20f, 0.13f, 0.08f), pink, false);
            AddSphere(bow, "Knot", new Vector3(0f, 0f, -0.02f), new Vector3(0.085f, 0.085f, 0.075f), pinkDark, false);
            AddBox(bow, "TailL", new Vector3(-0.08f, -0.10f, 0f), new Vector3(0.055f, 0.17f, 0.025f), pink, false, new Vector3(0f, 0f, 20f));
            AddBox(bow, "TailR", new Vector3(0.08f, -0.10f, 0f), new Vector3(0.055f, 0.17f, 0.025f), pink, false, new Vector3(0f, 0f, -20f));
        }

        private static GameObject BuildPlaceholderRabbit(Transform pivot, string rootName)
        {
            Material white = CreateLit("PlaceholderWhite", new Color32(255, 252, 248, 255));
            Material pink = CreateLit("PlaceholderPink", RibbonPink);
            GameObject root = new GameObject(string.IsNullOrEmpty(rootName) ? "PlaceholderRabbit" : rootName + "_placeholder");
            root.transform.SetParent(pivot, false);
            AddSphere(root.transform, "Body", new Vector3(0f, 0.55f, 0f), new Vector3(0.75f, 0.95f, 0.65f), white, false);
            AddSphere(root.transform, "Head", new Vector3(0f, 1.25f, 0f), new Vector3(0.8f, 0.72f, 0.75f), white, false);
            AddSphere(root.transform, "EarL", new Vector3(-0.22f, 1.85f, 0f), new Vector3(0.18f, 0.7f, 0.18f), white, false);
            AddSphere(root.transform, "EarR", new Vector3(0.22f, 1.85f, 0f), new Vector3(0.18f, 0.7f, 0.18f), white, false);
            AddSphere(root.transform, "Tail", new Vector3(0f, 0.5f, -0.35f), new Vector3(0.25f, 0.25f, 0.25f), white, false);
            AddSphere(root.transform, "Nose", new Vector3(0f, 1.22f, 0.38f), new Vector3(0.1f, 0.08f, 0.08f), pink, false);
            return root;
        }

        // ------------------------------------------------------------------ particles

        private static ParticleSystem CreateParticleFx(string name, Transform parent, Vector3 localPos, Color color,
            int burstCount, float lifetime, float speed, float size, Texture2D texture, bool coinSparkle)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startLifetime = lifetime;
            main.startSpeed = speed;
            main.startSize = size;
            main.startColor = color;
            main.maxParticles = burstCount * 3;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = coinSparkle ? 0.15f : 0.7f;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)burstCount) });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = coinSparkle ? 0.12f : 0.3f;

            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader != null && renderer != null)
            {
                string matName = coinSparkle ? "CoinSparkleFX" : "CrashFX";
                string matPath = MaterialsFolder + "/" + matName + ".mat";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null)
                {
                    mat = new Material(shader);
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                else
                {
                    mat.shader = shader;
                }
                ConfigureParticleMaterial(mat, texture);
                renderer.sharedMaterial = mat;
            }
            return ps;
        }

        /// <summary>Turns the URP particle material transparent (alpha blended, ZWrite off) so sparkles/dust are soft, not opaque squares.</summary>
        private static void ConfigureParticleMaterial(Material mat, Texture2D texture)
        {
            mat.SetColor("_BaseColor", Color.white);
            if (texture != null)
            {
                mat.SetTexture("_BaseMap", texture);
            }
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.renderQueue = (int)RenderQueue.Transparent;
            EditorUtility.SetDirty(mat);
        }

        /// <summary>
        /// Translucent rainbow aura material (seq 645 #9 / seq 841): alpha blended, ZWrite off, but
        /// renderQueue 2450 (inside URP's opaque range) so the aura is drawn with the opaque geometry and
        /// objects drawn later (Kiki, far obstacles) still paint over it — it never hides obstacles ahead.
        /// </summary>
        private static Material CreateAuraMaterial(string fileName, Texture texture)
        {
            string path = MaterialsFolder + "/" + fileName + ".mat";
            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
            {
                shader = Shader.Find("Unlit/Transparent");
            }
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, path);
            }
            else
            {
                mat.shader = shader;
            }
            if (texture != null)
            {
                mat.SetTexture("_BaseMap", texture);
            }
            mat.SetColor("_BaseColor", new Color(1f, 1f, 1f, 0.42f));
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.SetInt("_ZTest", (int)CompareFunction.LessEqual);
            mat.SetFloat("_Cull", 0f);
            mat.renderQueue = 2450;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        /// <summary>Running dust puffs kicked up under Kiki's feet (seq 618). Loop + rate controlled by PlayerController.</summary>
        private static ParticleSystem CreateDustFx(Transform playerRoot, Texture2D sparkleTex)
        {
            GameObject go = new GameObject("FootDustFX");
            go.transform.SetParent(playerRoot, false);
            go.transform.localPosition = new Vector3(0f, 0.06f, -0.08f);

            ParticleSystem ps = go.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.40f, 0.72f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.2f, 2.2f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.18f, 0.34f);
            main.startColor = new Color(1f, 0.80f, 0.87f, 0.85f); // pink-tinted so the dust reads against the pale road
            main.maxParticles = 90;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = -0.02f;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 24f;
            shape.radius = 0.16f;
            shape.rotation = new Vector3(0f, 180f, 0f); // puffs shoot backwards, away from the run direction

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = ps.colorOverLifetime;
            colorOverLifetime.enabled = true;
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(new Color(1f, 0.82f, 0.88f), 0f), new GradientColorKey(new Color(1f, 0.86f, 0.92f), 1f) },
                new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0f, 1f) });
            colorOverLifetime.color = gradient;

            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader != null && renderer != null)
            {
                string matPath = MaterialsFolder + "/DustFX.mat";
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                if (mat == null)
                {
                    mat = new Material(shader);
                    AssetDatabase.CreateAsset(mat, matPath);
                }
                else
                {
                    mat.shader = shader;
                }
                ConfigureParticleMaterial(mat, sparkleTex);
                renderer.sharedMaterial = mat;
            }
            return ps;
        }

        // ------------------------------------------------------------------ prefabs

        private static GameObject SavePrefab(GameObject root, string prefabPath)
        {
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, prefabPath);
            UnityEngine.Object.DestroyImmediate(root);
            return prefab;
        }

        private static GameObject CreateCratePrefab(Material crateMat, Material woodMat)
        {
            GameObject root = new GameObject("ObstacleCrate");
            ObstacleMover mover = root.AddComponent<ObstacleMover>();
            SerializedObject so = new SerializedObject(mover);
            SetFloat(so, "halfWidth", 0.56f);
            SetFloat(so, "halfDepth", 0.46f);
            SetFloat(so, "height", 1.12f);
            so.ApplyModifiedPropertiesWithoutUndo();

            // Plain wood box + dedicated front quad (seq 640 #2): the built-in cube's -Z face showed the
            // crate face texture upside-down, so the face is drawn on an explicit quad with upright UVs.
            AddBox(root.transform, "Visual", new Vector3(0f, 0.56f, 0f), new Vector3(1.12f, 1.12f, 1.0f), woodMat, false);
            GameObject face = new GameObject("FaceQuad");
            face.transform.SetParent(root.transform, false);
            face.transform.localPosition = new Vector3(0f, 0.56f, -0.503f);
            face.transform.localRotation = Quaternion.identity;
            face.transform.localScale = new Vector3(1.08f, 1.08f, 1f);
            MeshFilter faceFilter = face.AddComponent<MeshFilter>();
            faceFilter.sharedMesh = CreateQuadMeshAsset("CrateFaceQuad");
            MeshRenderer faceRenderer = face.AddComponent<MeshRenderer>();
            faceRenderer.sharedMaterial = crateMat;
            faceRenderer.shadowCastingMode = ShadowCastingMode.Off;
            faceRenderer.receiveShadows = true;
            return SavePrefab(root, PrefabsFolder + "/ObstacleCrate.prefab");
        }

        private static GameObject CreateConePrefab(Material blue, Material blueDark, Material white)
        {
            GameObject root = new GameObject("ObstacleCone");
            ObstacleMover mover = root.AddComponent<ObstacleMover>();
            SerializedObject so = new SerializedObject(mover);
            SetFloat(so, "halfWidth", 0.42f);
            SetFloat(so, "halfDepth", 0.42f);
            SetFloat(so, "height", 1.18f);
            so.ApplyModifiedPropertiesWithoutUndo();

            AddBox(root.transform, "Base", new Vector3(0f, 0.05f, 0f), new Vector3(0.80f, 0.10f, 0.80f), blueDark, false);
            CreateConeObject(root.transform, "Body", new Vector3(0f, 0.10f, 0f), new Vector3(0.68f, 1.08f, 0.68f), blue, false);
            AddCylinder(root.transform, "Stripe", new Vector3(0f, 0.62f, 0f), new Vector3(0.46f, 0.07f, 0.46f), white, false);
            return SavePrefab(root, PrefabsFolder + "/ObstacleCone.prefab");
        }

        private static GameObject CreateBarricadePrefab(Material striped, Material leg)
        {
            GameObject root = new GameObject("ObstacleBarricade");
            ObstacleMover mover = root.AddComponent<ObstacleMover>();
            SerializedObject so = new SerializedObject(mover);
            SetFloat(so, "halfWidth", 0.84f);
            SetFloat(so, "halfDepth", 0.30f);
            SetFloat(so, "height", 1.05f);
            so.ApplyModifiedPropertiesWithoutUndo();

            AddBox(root.transform, "LegL", new Vector3(-0.64f, 0.42f, 0f), new Vector3(0.11f, 0.84f, 0.11f), leg, false);
            AddBox(root.transform, "LegR", new Vector3(0.64f, 0.42f, 0f), new Vector3(0.11f, 0.84f, 0.11f), leg, false);
            AddBox(root.transform, "BoardFront", new Vector3(0f, 0.76f, -0.04f), new Vector3(1.72f, 0.58f, 0.10f), striped, false);
            AddBox(root.transform, "FootL", new Vector3(-0.64f, 0.05f, 0f), new Vector3(0.34f, 0.10f, 0.46f), leg, false);
            AddBox(root.transform, "FootR", new Vector3(0.64f, 0.05f, 0f), new Vector3(0.34f, 0.10f, 0.46f), leg, false);
            return SavePrefab(root, PrefabsFolder + "/ObstacleBarricade.prefab");
        }

        private static GameObject CreateCoinPrefab(Material gold, Material goldLight)
        {
            GameObject root = new GameObject("Coin");
            root.AddComponent<CoinPickup>();

            GameObject visual = AddCylinder(root.transform, "CoinDisc", Vector3.zero, new Vector3(0.76f, 0.05f, 0.76f), gold, false);
            visual.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            GameObject inner = AddCylinder(root.transform, "CoinInner", new Vector3(0f, 0f, -0.015f), new Vector3(0.56f, 0.052f, 0.56f), goldLight, false);
            inner.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            return SavePrefab(root, PrefabsFolder + "/Coin.prefab");
        }

        // ------------------------------------------------------------------ UI

        private static UiRefs BuildUi(GameManager gameManager, KikiAssets[] characters)
        {
            UiRefs ui = new UiRefs();
            Font font = AssetDatabase.LoadAssetAtPath<Font>(FontsFolder + "/Jua-Regular.ttf");
            if (font == null)
            {
                Debug.LogWarning("[NeonRunnerBuilder] Jua font missing; using built-in LegacyRuntime font.");
                font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }

            Sprite coinSprite = AssetDatabase.LoadAssetAtPath<Sprite>(TexturesFolder + "/CoinIcon.png");
            Sprite heartSprite = AssetDatabase.LoadAssetAtPath<Sprite>(TexturesFolder + "/HeartIcon.png");
            Sprite buttonSprite = AssetDatabase.LoadAssetAtPath<Sprite>(TexturesFolder + "/ButtonGradient.png");
            Sprite ribbonSprite = AssetDatabase.LoadAssetAtPath<Sprite>(TexturesFolder + "/RibbonPill.png");
            Sprite circleSprite = AssetDatabase.LoadAssetAtPath<Sprite>(TexturesFolder + "/CircleButton.png");
            Sprite playSprite = AssetDatabase.LoadAssetAtPath<Sprite>(TexturesFolder + "/PlayTriangle.png");
            Sprite cardSprite = AssetDatabase.LoadAssetAtPath<Sprite>(TexturesFolder + "/WhiteCard.png");
            Sprite roundSprite = AssetDatabase.LoadAssetAtPath<Sprite>(TexturesFolder + "/WhiteRoundRect.png");
            Sprite rainbowSprite = AssetDatabase.LoadAssetAtPath<Sprite>(TexturesFolder + "/RainbowBar.png");
            Sprite solidCircleSprite = AssetDatabase.LoadAssetAtPath<Sprite>(TexturesFolder + "/SolidCircle.png");
            Sprite helpIllus1Sprite = AssetDatabase.LoadAssetAtPath<Sprite>(TexturesFolder + "/Help1.png");
            Sprite helpIllus2Sprite = AssetDatabase.LoadAssetAtPath<Sprite>(TexturesFolder + "/Help2.png");
            Sprite helpIllus3Sprite = AssetDatabase.LoadAssetAtPath<Sprite>(TexturesFolder + "/Help3.png");
            Sprite helpIllus4Sprite = AssetDatabase.LoadAssetAtPath<Sprite>(TexturesFolder + "/Help4.png");

            GameObject canvasGo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 0;
            ui.canvas = canvas;

            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

            // Settings / leaderboard controller lives on the Canvas and finds its widgets by name.
            MenuController menu = canvasGo.AddComponent<MenuController>();
            ui.menu = menu;

            Color white = new Color(1f, 1f, 1f, 1f);
            Color darkInk = new Color(0.36f, 0.25f, 0.33f, 1f);
            Color pinkInk = new Color(0.93f, 0.30f, 0.55f, 1f);
            Color softInk = new Color(0.52f, 0.44f, 0.50f, 1f);
            Color mintTint = new Color(0.60f, 0.93f, 0.82f, 1f);
            Color goldColor = new Color(1f, 0.84f, 0.35f, 1f);
            Color silverColor = new Color(0.78f, 0.83f, 0.90f, 1f);
            Color bronzeColor = new Color(0.90f, 0.65f, 0.45f, 1f);

            // Every HUD/panel lives inside a Screen.safeArea container (androidRenderOutsideSafeArea = 1, seq 640 #2).
            RectTransform safeRoot = CreateUiRect("SafeArea", canvasGo.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            safeRoot.gameObject.AddComponent<SafeAreaFitter>();

            // ================================================================ HUD
            RectTransform hud = CreateUiRect("HUD", safeRoot, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

            // v1.1.2 #1/#6: score card + coin + hearts + fever all live under HUDScores, which GameManager
            // shows only while Playing/Paused (Ready = clean title, GameOver = no fever % over the title).
            RectTransform hudScores = CreateUiRect("HUDScores", hud, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            ui.hudScores = hudScores.gameObject;

            // Top-left: coin icon + count
            RectTransform coinIconRt = CreateUiRect("CoinIcon", hudScores, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -22f), new Vector2(64f, 64f));
            Image coinIcon = coinIconRt.gameObject.AddComponent<Image>();
            coinIcon.sprite = coinSprite;
            coinIcon.preserveAspect = true;
            coinIcon.raycastTarget = false;

            RectTransform coinTextRt = CreateUiRect("CoinText", hudScores, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(96f, -26f), new Vector2(140f, 56f));
            ui.coinText = CreateText(coinTextRt, "0", font, 52, TextAnchor.MiddleLeft, white, true, true);

            // Top-center: score card ("점수" + number in a white rounded card, clear of the hearts)
            RectTransform scoreCardRt = CreateUiRect("ScoreCard", hudScores, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -12f), new Vector2(330f, 146f));
            CreatePanelImage(scoreCardRt, cardSprite, new Color(1f, 1f, 1f, 0.94f), true);
            RectTransform scoreLabelRt = CreateUiRect("ScoreLabel", scoreCardRt, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -8f), new Vector2(260f, 38f));
            CreateText(scoreLabelRt, "점수", font, 32, TextAnchor.MiddleCenter, softInk, true, false);
            RectTransform scoreRt = CreateUiRect("ScoreText", scoreCardRt, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(300f, 96f));
            ui.scoreText = CreateText(scoreRt, "0", font, 84, TextAnchor.MiddleCenter, pinkInk, true, false);
            ui.scoreText.resizeTextForBestFit = true;
            ui.scoreText.resizeTextMinSize = 44;
            ui.scoreText.resizeTextMaxSize = 84;

            // Top-right: pause button
            RectTransform pauseRt = CreateUiRect("PauseButton", hud, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-22f, -18f), new Vector2(92f, 92f));
            Image pauseImage = pauseRt.gameObject.AddComponent<Image>();
            pauseImage.sprite = circleSprite;
            pauseImage.preserveAspect = true;
            Button pauseButton = pauseRt.gameObject.AddComponent<Button>();
            pauseButton.targetGraphic = pauseImage;
            ConfigureButtonColors(pauseButton);
            UnityEventTools.AddPersistentListener(pauseButton.onClick, new UnityEngine.Events.UnityAction(gameManager.OnPausePressed));
            ui.pauseButton = pauseButton;
            RectTransform bar1 = CreateUiRect("Bar1", pauseRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-12f, 0f), new Vector2(13f, 42f));
            CreateSolidImage(bar1, new Color32(255, 143, 184, 255));
            RectTransform bar2 = CreateUiRect("Bar2", pauseRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(12f, 0f), new Vector2(13f, 42f));
            CreateSolidImage(bar2, new Color32(255, 143, 184, 255));

            // Hearts x3 underneath the coin count
            ui.heartIcons = new Image[3];
            for (int i = 0; i < 3; i++)
            {
                RectTransform heartRt = CreateUiRect("Heart" + i, hudScores, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f + i * 62f, -98f), new Vector2(56f, 56f));
                Image heart = heartRt.gameObject.AddComponent<Image>();
                heart.sprite = heartSprite;
                heart.preserveAspect = true;
                heart.raycastTarget = false;
                heart.color = white;
                ui.heartIcons[i] = heart;
            }

            // Best-score ribbon underneath the pause button (top-right)
            RectTransform ribbonRt = CreateUiRect("BestRibbon", hud, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-22f, -116f), new Vector2(236f, 58f));
            Image ribbon = ribbonRt.gameObject.AddComponent<Image>();
            ribbon.sprite = ribbonSprite;
            ribbon.type = Image.Type.Sliced;
            ribbon.raycastTarget = false;
            RectTransform bestTextRt = CreateUiRect("BestScoreText", ribbonRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            ui.bestScoreText = CreateText(bestTextRt, "최고 0", font, 34, TextAnchor.MiddleCenter, white, true, true);

            // Fever gauge row: label + rainbow fill bar + percentage
            RectTransform feverLabelRt = CreateUiRect("FeverLabel", hudScores, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -174f), new Vector2(96f, 44f));
            CreateText(feverLabelRt, "피버", font, 38, TextAnchor.MiddleLeft, pinkInk, true, true);
            RectTransform feverBarRt = CreateUiRect("FeverBar", hudScores, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(112f, -178f), new Vector2(636f, 34f));
            CreatePanelImage(feverBarRt, roundSprite, new Color(1f, 1f, 1f, 0.95f), true);
            RectTransform feverFillRt = CreateUiRect("FeverBarFill", feverBarRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            feverFillRt.offsetMin = new Vector2(4f, 4f);
            feverFillRt.offsetMax = new Vector2(-4f, -4f);
            Image feverFill = feverFillRt.gameObject.AddComponent<Image>();
            feverFill.sprite = rainbowSprite;
            feverFill.type = Image.Type.Filled;
            feverFill.fillMethod = Image.FillMethod.Horizontal;
            feverFill.fillOrigin = 0;
            feverFill.fillAmount = 0f;
            feverFill.raycastTarget = false;
            ui.feverFill = feverFill;
            RectTransform feverTextRt = CreateUiRect("FeverText", hudScores, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(760f, -174f), new Vector2(130f, 44f));
            ui.feverText = CreateText(feverTextRt, "0%", font, 38, TextAnchor.MiddleLeft, pinkInk, true, true);

            // Bottom jump hint (visual hint only — not a button; the label swaps with the jump setting)
            RectTransform hintRt = CreateUiRect("JumpHint", safeRoot, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 44f), new Vector2(460f, 250f));
            ui.jumpHint = hintRt.gameObject;
            // v1.1.2 #3: no round background — two stacked white chevrons (V shapes) + bigger centered text.
            Color chevronColor = new Color(1f, 1f, 1f, 0.95f);
            for (int c = 0; c < 2; c++)
            {
                string chevName = c == 0 ? "ChevronTop" : "ChevronBottom";
                float chevY = c == 0 ? 186f : 144f;
                RectTransform chevRt = CreateUiRect(chevName, hintRt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0.5f), new Vector2(0f, chevY), new Vector2(84f, 44f));
                RectTransform chevL = CreateUiRect("StrokeL", chevRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-15f, 0f), new Vector2(15f, 48f));
                chevL.localRotation = Quaternion.Euler(0f, 0f, -45f);
                CreateSolidImage(chevL, chevronColor);
                RectTransform chevR = CreateUiRect("StrokeR", chevRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(15f, 0f), new Vector2(15f, 48f));
                chevR.localRotation = Quaternion.Euler(0f, 0f, 45f);
                CreateSolidImage(chevR, chevronColor);
            }
            RectTransform jumpLabelRt = CreateUiRect("JumpTitle", hintRt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 58f), new Vector2(320f, 60f));
            CreateText(jumpLabelRt, "점프", font, 48, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.97f), true, true);
            RectTransform jumpSubRt = CreateUiRect("JumpHowTo", hintRt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 8f), new Vector2(440f, 50f));
            ui.jumpHintLabel = CreateText(jumpSubRt, "위로 스와이프", font, 40, TextAnchor.MiddleCenter, new Color(1f, 1f, 1f, 0.97f), true, true);

            // v1.1.2 #9: stage-theme entry banner (fades in/out; never blocks touches).
            RectTransform bannerRt = CreateUiRect("StageBanner", safeRoot, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -296f), new Vector2(560f, 88f));
            CanvasGroup bannerGroup = bannerRt.gameObject.AddComponent<CanvasGroup>();
            bannerGroup.alpha = 0f;
            bannerGroup.blocksRaycasts = false;
            bannerGroup.interactable = false;
            RectTransform bannerPillRt = CreateUiRect("Pill", bannerRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Image bannerPill = bannerPillRt.gameObject.AddComponent<Image>();
            bannerPill.sprite = ribbonSprite;
            bannerPill.type = Image.Type.Sliced;
            bannerPill.color = new Color32(255, 143, 184, 255);
            bannerPill.raycastTarget = false;
            RectTransform bannerTextRt = CreateUiRect("Text", bannerRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Text bannerText = CreateText(bannerTextRt, "벚꽃 스테이지 시작!", font, 44, TextAnchor.MiddleCenter, white, true, false);
            ui.bannerGroup = bannerGroup;
            ui.bannerPill = bannerPill;
            ui.bannerText = bannerText;

            // ================================================================ ReadyPanel
            RectTransform readyRt = CreateUiRect("ReadyPanel", safeRoot, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            ui.readyPanel = readyRt.gameObject;

            RectTransform startRt = CreateUiRect("StartButton", readyRt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 132f), new Vector2(800f, 210f));
            Button startButton = CreateSpriteButton(startRt, buttonSprite, true, new UnityEngine.Events.UnityAction(gameManager.OnStartPressed));
            ui.startButton = startButton;

            RectTransform playRt = CreateUiRect("PlayIcon", startRt, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(78f, 0f), new Vector2(98f, 98f));
            Image playImage = playRt.gameObject.AddComponent<Image>();
            playImage.sprite = playSprite;
            playImage.preserveAspect = true;
            playImage.raycastTarget = false;

            RectTransform startLabelRt = CreateUiRect("Label", startRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(46f, 4f), Vector2.zero);
            Text startLabel = CreateText(startLabelRt, "게임 시작", font, 92, TextAnchor.MiddleCenter, white, true, true);
            Outline startOutline = startLabelRt.gameObject.AddComponent<Outline>();
            startOutline.effectColor = new Color(0.86f, 0.42f, 0.58f, 0.9f);
            startOutline.effectDistance = new Vector2(3f, -3f);

            // Title-menu entries: 설정 / 순위 (top-right, under the best ribbon)
            RectTransform readySettingsRt = CreateUiRect("ReadySettingsButton", readyRt, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-22f, -186f), new Vector2(180f, 68f));
            CreateFlatButton(readySettingsRt, roundSprite, new Color(1f, 1f, 1f, 0.94f), new UnityEngine.Events.UnityAction(menu.OnOpenSettings));
            RectTransform readySettingsLabelRt = CreateUiRect("Label", readySettingsRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(readySettingsLabelRt, "설정", font, 38, TextAnchor.MiddleCenter, darkInk, true, false);

            RectTransform readyBoardRt = CreateUiRect("ReadyBoardButton", readyRt, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-22f, -262f), new Vector2(180f, 68f));
            CreateFlatButton(readyBoardRt, roundSprite, mintTint, new UnityEngine.Events.UnityAction(menu.OnOpenLeaderboard));
            RectTransform readyBoardLabelRt = CreateUiRect("Label", readyBoardRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(readyBoardLabelRt, "순위", font, 38, TextAnchor.MiddleCenter, new Color(0.05f, 0.40f, 0.33f, 1f), true, false);

            // v1.1.2 #8: ? help button on the title (사용법 도움말)
            RectTransform readyHelpRt = CreateUiRect("ReadyHelpButton", readyRt, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-22f, -338f), new Vector2(180f, 68f));
            CreateFlatButton(readyHelpRt, roundSprite, new Color(1f, 1f, 1f, 0.94f), new UnityEngine.Events.UnityAction(menu.OnOpenHelp));
            RectTransform readyHelpLabelRt = CreateUiRect("Label", readyHelpRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(readyHelpLabelRt, "? 도움말", font, 34, TextAnchor.MiddleCenter, pinkInk, true, false);

            // v1.1.3: 캐릭터 button on the title (re-entry to the 10-character board, X closes)
            RectTransform readyCharacterRt = CreateUiRect("ReadyCharacterButton", readyRt, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-22f, -414f), new Vector2(180f, 68f));
            CreateFlatButton(readyCharacterRt, roundSprite, new Color32(255, 214, 89, 255), new UnityEngine.Events.UnityAction(menu.OnOpenCharacterSelect));
            RectTransform readyCharacterLabelRt = CreateUiRect("Label", readyCharacterRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(readyCharacterLabelRt, "캐릭터", font, 38, TextAnchor.MiddleCenter, darkInk, true, false);

            // ================================================================ PausePanel
            RectTransform pausePanelRt = CreateUiRect("PausePanel", safeRoot, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            ui.pausePanel = pausePanelRt.gameObject;
            Image pauseDim = pausePanelRt.gameObject.AddComponent<Image>();
            pauseDim.color = new Color(0.20f, 0.13f, 0.28f, 0.62f);

            RectTransform pauseTitleRt = CreateUiRect("PauseTitle", pausePanelRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 180f), new Vector2(800f, 180f));
            Text pauseTitle = CreateText(pauseTitleRt, "일시정지", font, 132, TextAnchor.MiddleCenter, white, true, true);
            pauseTitle.gameObject.AddComponent<Outline>().effectColor = new Color(0.95f, 0.42f, 0.62f, 0.9f);

            RectTransform resumeRt = CreateUiRect("ResumeButton", pausePanelRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -110f), new Vector2(620f, 176f));
            Button resumeButton = CreateSpriteButton(resumeRt, buttonSprite, true, new UnityEngine.Events.UnityAction(gameManager.OnResumePressed));
            ui.resumeButton = resumeButton;
            RectTransform resumeLabelRt = CreateUiRect("Label", resumeRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(resumeLabelRt, "계속하기", font, 78, TextAnchor.MiddleCenter, white, true, true);

            RectTransform pauseSettingsRt = CreateUiRect("PauseSettingsButton", pausePanelRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -310f), new Vector2(420f, 130f));
            CreateFlatButton(pauseSettingsRt, roundSprite, new Color(1f, 1f, 1f, 0.95f), new UnityEngine.Events.UnityAction(menu.OnOpenSettings));
            RectTransform pauseSettingsLabelRt = CreateUiRect("Label", pauseSettingsRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(pauseSettingsLabelRt, "설정", font, 64, TextAnchor.MiddleCenter, darkInk, true, false);

            // v1.1.2 #8: ? help button on the pause menu
            RectTransform pauseHelpRt = CreateUiRect("PauseHelpButton", pausePanelRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -450f), new Vector2(130f, 130f));
            Image pauseHelpImg = pauseHelpRt.gameObject.AddComponent<Image>();
            pauseHelpImg.sprite = solidCircleSprite;
            pauseHelpImg.preserveAspect = true;
            pauseHelpImg.color = new Color32(255, 143, 184, 255);
            pauseHelpImg.raycastTarget = true;
            Button pauseHelpBtn = pauseHelpRt.gameObject.AddComponent<Button>();
            pauseHelpBtn.targetGraphic = pauseHelpImg;
            ConfigureButtonColors(pauseHelpBtn);
            UnityEventTools.AddPersistentListener(pauseHelpBtn.onClick, new UnityEngine.Events.UnityAction(menu.OnOpenHelp));
            RectTransform pauseHelpLabelRt = CreateUiRect("Label", pauseHelpRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(pauseHelpLabelRt, "?", font, 80, TextAnchor.MiddleCenter, white, true, false);

            // ================================================================ GameOverPanel
            RectTransform overRt = CreateUiRect("GameOverPanel", safeRoot, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            ui.gameOverPanel = overRt.gameObject;
            Image overDim = overRt.gameObject.AddComponent<Image>();
            overDim.color = new Color(0.20f, 0.13f, 0.28f, 0.16f);

            RectTransform overTitleRt = CreateUiRect("Title", overRt, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -110f), new Vector2(900f, 190f));
            Text overTitle = CreateText(overTitleRt, "게임 오버", font, 128, TextAnchor.MiddleCenter, white, true, true);
            overTitle.gameObject.AddComponent<Outline>().effectColor = new Color(0.95f, 0.42f, 0.62f, 0.9f);

            // Result card keeps score/best text off Kiki's belly (seq 640 #2).
            RectTransform resultCardRt = CreateUiRect("ResultCard", overRt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 478f), new Vector2(780f, 246f));
            CreatePanelImage(resultCardRt, cardSprite, new Color(1f, 1f, 1f, 0.93f), true);
            RectTransform finalScoreRt = CreateUiRect("FinalScoreText", resultCardRt, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -26f), new Vector2(740f, 110f));
            ui.finalScoreText = CreateText(finalScoreRt, "점수 0", font, 84, TextAnchor.MiddleCenter, pinkInk, true, false);
            RectTransform finalBestRt = CreateUiRect("FinalBestText", resultCardRt, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -146f), new Vector2(740f, 76f));
            ui.finalBestText = CreateText(finalBestRt, "최고 0", font, 52, TextAnchor.MiddleCenter, darkInk, true, false);

            RectTransform registerRt = CreateUiRect("RegisterButton", overRt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 300f), new Vector2(640f, 138f));
            // v1.1.3 (#50095, #50164): goes to the score board first (nickname check → [등록] POSTs), never POSTs here.
            Button registerButton = CreateSpriteButton(registerRt, buttonSprite, true, new UnityEngine.Events.UnityAction(menu.OnGoToSubmitScore));
            RectTransform registerLabelRt = CreateUiRect("Label", registerRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(registerLabelRt, "내 점수 등록", font, 72, TextAnchor.MiddleCenter, white, true, true);

            RectTransform restartRt = CreateUiRect("RestartButton", overRt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-168f, 160f), new Vector2(336f, 112f));
            Button restartButton = CreateSpriteButton(restartRt, buttonSprite, true, new UnityEngine.Events.UnityAction(gameManager.OnRestartPressed));
            ui.restartButton = restartButton;
            RectTransform restartLabelRt = CreateUiRect("Label", restartRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(restartLabelRt, "다시 시작", font, 56, TextAnchor.MiddleCenter, white, true, true);

            RectTransform overBoardRt = CreateUiRect("GameOverBoardButton", overRt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(168f, 160f), new Vector2(336f, 112f));
            CreateFlatButton(overBoardRt, roundSprite, mintTint, new UnityEngine.Events.UnityAction(menu.OnOpenLeaderboard));
            RectTransform overBoardLabelRt = CreateUiRect("Label", overBoardRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(overBoardLabelRt, "순위 보기", font, 56, TextAnchor.MiddleCenter, new Color(0.05f, 0.40f, 0.33f, 1f), true, false);

            RectTransform gameOverStatusRt = CreateUiRect("GameOverStatusText", overRt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 60f), new Vector2(980f, 56f));
            CreateText(gameOverStatusRt, "", font, 34, TextAnchor.MiddleCenter, new Color(1f, 0.96f, 0.98f, 1f), true, true);

            // ================================================================ SettingsPanel (seq 645 #8 + seq 841)
            RectTransform settingsRt = CreateUiRect("SettingsPanel", safeRoot, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Image settingsDim = settingsRt.gameObject.AddComponent<Image>();
            settingsDim.color = new Color(0.20f, 0.13f, 0.28f, 0.55f);

            RectTransform settingsCard = CreateUiRect("SettingsCard", settingsRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 10f), new Vector2(940f, 1180f));
            CreatePanelImage(settingsCard, cardSprite, new Color(1f, 0.985f, 0.99f, 0.99f), true);

            RectTransform sTitleRt = CreateUiRect("Title", settingsCard, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -34f), new Vector2(420f, 96f));
            CreateText(sTitleRt, "설정", font, 76, TextAnchor.MiddleLeft, pinkInk, true, false);

            // v1.1.2 #8: ? help button on the settings card (left of the X close button)
            RectTransform settingsHelpRt = CreateUiRect("SettingsHelpButton", settingsCard, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-130f, -30f), new Vector2(84f, 84f));
            Image settingsHelpImg = settingsHelpRt.gameObject.AddComponent<Image>();
            settingsHelpImg.sprite = solidCircleSprite;
            settingsHelpImg.preserveAspect = true;
            settingsHelpImg.color = new Color32(255, 143, 184, 255);
            settingsHelpImg.raycastTarget = true;
            Button settingsHelpBtn = settingsHelpRt.gameObject.AddComponent<Button>();
            settingsHelpBtn.targetGraphic = settingsHelpImg;
            ConfigureButtonColors(settingsHelpBtn);
            UnityEventTools.AddPersistentListener(settingsHelpBtn.onClick, new UnityEngine.Events.UnityAction(menu.OnOpenHelp));
            RectTransform settingsHelpLabelRt = CreateUiRect("Label", settingsHelpRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(settingsHelpLabelRt, "?", font, 54, TextAnchor.MiddleCenter, white, true, false);

            CreateCloseButton(settingsCard, "SettingsCloseButton", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-30f, -30f), new Vector2(84f, 84f), circleSprite, new UnityEngine.Events.UnityAction(menu.OnCloseSettings));

            // BGM row
            RectTransform bgmLabelRt = CreateUiRect("BgmLabel", settingsCard, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -146f), new Vector2(160f, 62f));
            CreateText(bgmLabelRt, "BGM", font, 52, TextAnchor.MiddleLeft, darkInk, true, false);
            RectTransform bgmSubRt = CreateUiRect("BgmSub", settingsCard, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(196f, -158f), new Vector2(300f, 46f));
            CreateText(bgmSubRt, "배경음악", font, 34, TextAnchor.MiddleLeft, softInk, false, false);
            CreateToggle(settingsCard, "SettingBgmToggle", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-48f, -144f), new Vector2(132f, 72f), roundSprite, circleSprite, new UnityEngine.Events.UnityAction(menu.OnBgmToggle));
            CreateSlider(settingsCard, "SettingBgmSlider", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -222f), new Vector2(844f, 38f), roundSprite, circleSprite, new UnityEngine.Events.UnityAction<float>(menu.OnBgmSliderChanged));

            // SFX row
            RectTransform sfxLabelRt = CreateUiRect("SfxLabel", settingsCard, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -290f), new Vector2(200f, 62f));
            CreateText(sfxLabelRt, "효과음", font, 52, TextAnchor.MiddleLeft, darkInk, true, false);
            RectTransform sfxSubRt = CreateUiRect("SfxSub", settingsCard, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(216f, -302f), new Vector2(160f, 46f));
            CreateText(sfxSubRt, "SFX", font, 34, TextAnchor.MiddleLeft, softInk, false, false);
            CreateToggle(settingsCard, "SettingSfxToggle", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-48f, -288f), new Vector2(132f, 72f), roundSprite, circleSprite, new UnityEngine.Events.UnityAction(menu.OnSfxToggle));
            CreateSlider(settingsCard, "SettingSfxSlider", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -366f), new Vector2(844f, 38f), roundSprite, circleSprite, new UnityEngine.Events.UnityAction<float>(menu.OnSfxSliderChanged));

            // Jump mode row
            RectTransform jumpToggleLabelRt = CreateUiRect("JumpLabel", settingsCard, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -432f), new Vector2(620f, 62f));
            CreateText(jumpToggleLabelRt, "위로 스와이프 점프", font, 50, TextAnchor.MiddleLeft, darkInk, true, false);
            RectTransform jumpToggleSubRt = CreateUiRect("JumpSub", settingsCard, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -502f), new Vector2(844f, 44f));
            CreateText(jumpToggleSubRt, "켜면 위로 스와이프 · 끄면 화면 톡 치기", font, 34, TextAnchor.MiddleLeft, softInk, false, false);
            CreateToggle(settingsCard, "SettingSwipeJumpToggle", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-48f, -426f), new Vector2(132f, 72f), roundSprite, circleSprite, new UnityEngine.Events.UnityAction(menu.OnSwipeJumpToggle));

            // Vibration row
            RectTransform vibLabelRt = CreateUiRect("VibrationLabel", settingsCard, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -568f), new Vector2(160f, 62f));
            CreateText(vibLabelRt, "진동", font, 52, TextAnchor.MiddleLeft, darkInk, true, false);
            RectTransform vibSubRt = CreateUiRect("VibrationSub", settingsCard, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(168f, -580f), new Vector2(420f, 46f));
            CreateText(vibSubRt, "코인 · 버튼 · 충돌 피드백", font, 34, TextAnchor.MiddleLeft, softInk, false, false);
            CreateToggle(settingsCard, "SettingVibrationToggle", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-48f, -566f), new Vector2(132f, 72f), roundSprite, circleSprite, new UnityEngine.Events.UnityAction(menu.OnVibrationToggle));

            // Nickname section
            RectTransform sDividerRt = CreateUiRect("SettingsDivider", settingsCard, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -650f), new Vector2(844f, 3f));
            CreateSolidImage(sDividerRt, new Color(0.93f, 0.62f, 0.74f, 0.30f));
            RectTransform nickLabelRt = CreateUiRect("NicknameLabel", settingsCard, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -672f), new Vector2(300f, 60f));
            CreateText(nickLabelRt, "닉네임", font, 50, TextAnchor.MiddleLeft, darkInk, true, false);
            CreateInputField(settingsCard, "SettingsNicknameInput", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -740f), new Vector2(580f, 96f), roundSprite, font, "닉네임 입력", new UnityEngine.Events.UnityAction<string>(menu.OnNicknameValueChanged));
            RectTransform sRandomRt = CreateUiRect("SettingsRandomButton", settingsCard, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(642f, -740f), new Vector2(250f, 96f));
            CreateFlatButton(sRandomRt, roundSprite, mintTint, new UnityEngine.Events.UnityAction(menu.OnRandomNickname));
            RectTransform sRandomLabelRt = CreateUiRect("Label", sRandomRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(sRandomLabelRt, "랜덤", font, 46, TextAnchor.MiddleCenter, new Color(0.05f, 0.40f, 0.33f, 1f), true, false);
            RectTransform nickHintRt = CreateUiRect("NicknameHint", settingsCard, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -846f), new Vector2(844f, 42f));
            CreateText(nickHintRt, "비우면 서버가 랜덤 닉네임 생성 · 최대 16자", font, 32, TextAnchor.MiddleLeft, softInk, false, false);

            // v1.1.3: 캐릭터 변경 button between the nickname hint (bottom 888) and the close button (top 988)
            RectTransform settingsCharacterRt = CreateUiRect("SettingsCharacterButton", settingsCard, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -906f), new Vector2(844f, 76f));
            CreateFlatButton(settingsCharacterRt, roundSprite, mintTint, new UnityEngine.Events.UnityAction(menu.OnOpenCharacterSelect));
            RectTransform settingsCharacterLabelRt = CreateUiRect("SettingsCharacterLabel", settingsCharacterRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(settingsCharacterLabelRt, "캐릭터 변경 · 지금: 키키", font, 40, TextAnchor.MiddleCenter, new Color(0.05f, 0.40f, 0.33f, 1f), true, false);

            RectTransform sCloseBigRt = CreateUiRect("SettingsCloseBigButton", settingsCard, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 44f), new Vector2(760f, 148f));
            CreateSpriteButton(sCloseBigRt, buttonSprite, true, new UnityEngine.Events.UnityAction(menu.OnCloseSettings));
            RectTransform sCloseBigLabelRt = CreateUiRect("Label", sCloseBigRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(sCloseBigLabelRt, "닫기", font, 72, TextAnchor.MiddleCenter, white, true, true);

            // ================================================================ LeaderboardPanel (B plan, seq 841)
            RectTransform boardRt = CreateUiRect("LeaderboardPanel", safeRoot, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Image boardBg = boardRt.gameObject.AddComponent<Image>();
            boardBg.color = new Color(1f, 0.965f, 0.975f, 0.985f);
            boardBg.raycastTarget = true;

            RectTransform bTitleRt = CreateUiRect("Title", boardRt, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(900f, 104f));
            Text bTitle = CreateText(bTitleRt, "실시간 순위", font, 88, TextAnchor.MiddleCenter, pinkInk, true, false);
            Outline bTitleOutline = bTitleRt.gameObject.AddComponent<Outline>();
            bTitleOutline.effectColor = new Color(1f, 1f, 1f, 0.9f);
            bTitleOutline.effectDistance = new Vector2(3f, -3f);
            RectTransform bSubRt = CreateUiRect("Subtitle", boardRt, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -146f), new Vector2(900f, 44f));
            CreateText(bSubRt, "실시간 반영 · TOP 20 · 최대 500개 기록 보관", font, 32, TextAnchor.MiddleCenter, softInk, false, false);
            CreateCloseButton(boardRt, "LeaderboardCloseButton", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-24f, -32f), new Vector2(84f, 84f), circleSprite, new UnityEngine.Events.UnityAction(menu.OnCloseLeaderboard));

            // Top summary card: 내 최고점 | 내 순위
            RectTransform sumCard = CreateUiRect("SummaryCard", boardRt, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -198f), new Vector2(984f, 236f));
            CreatePanelImage(sumCard, cardSprite, new Color(1f, 1f, 1f, 0.97f), true);
            RectTransform myBestLabelRt = CreateUiRect("MyBestLabel", sumCard, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(36f, -22f), new Vector2(360f, 44f));
            CreateText(myBestLabelRt, "내 최고점", font, 34, TextAnchor.MiddleLeft, softInk, false, false);
            RectTransform myBestTextRt = CreateUiRect("MyBestText", sumCard, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(36f, -74f), new Vector2(440f, 110f));
            CreateText(myBestTextRt, "0점", font, 76, TextAnchor.MiddleLeft, pinkInk, true, false);
            RectTransform sumDividerRt = CreateUiRect("Divider", sumCard, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 0f), new Vector2(3f, 176f));
            CreateSolidImage(sumDividerRt, new Color(0.93f, 0.62f, 0.74f, 0.35f));
            RectTransform myRankLabelRt = CreateUiRect("MyRankLabel", sumCard, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 1f), new Vector2(40f, -22f), new Vector2(360f, 44f));
            CreateText(myRankLabelRt, "내 순위", font, 34, TextAnchor.MiddleLeft, softInk, false, false);
            RectTransform myRankTextRt = CreateUiRect("MyRankText", sumCard, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 1f), new Vector2(40f, -74f), new Vector2(300f, 110f));
            CreateText(myRankTextRt, "—", font, 76, TextAnchor.MiddleLeft, darkInk, true, false);
            RectTransform sumStarRt = CreateUiRect("SummaryStar", sumCard, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-30f, 0f), new Vector2(104f, 104f));
            Image sumStar = sumStarRt.gameObject.AddComponent<Image>();
            sumStar.sprite = coinSprite;
            sumStar.preserveAspect = true;
            sumStar.raycastTarget = false;

            // Podium (1st / 2nd / 3rd)
            RectTransform podiumRt = CreateUiRect("Podium", boardRt, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -448f), new Vector2(1000f, 500f));
            CreatePodiumEntry(podiumRt, 1, 0f, 0f, 150f, -160f, 50f, -208f, 46f, 200f, goldColor, "1ST", 62, circleSprite, roundSprite, font, darkInk, pinkInk);
            CreatePodiumEntry(podiumRt, 2, -330f, -62f, 122f, -190f, 44f, -234f, 44f, 150f, silverColor, "2ND", 52, circleSprite, roundSprite, font, darkInk, pinkInk);
            CreatePodiumEntry(podiumRt, 3, 330f, -62f, 122f, -190f, 44f, -234f, 44f, 118f, bronzeColor, "3RD", 48, circleSprite, roundSprite, font, darkInk, pinkInk);

            // Scrollable TOP 20 list (rows 4..20) — v1.1.3: stretches between the podium and the bottom group.
            // Top -965 (podium ends 948 + 17 gap), bottom +434 (status text top 424 + 10 gap).
            // Viewport height = SafeArea height - 1399 → 257px at 1656 (4 rows), 521px at 1920 (8 rows).
            RectTransform listViewportRt = CreateUiRect("BoardList", boardRt, new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            listViewportRt.offsetMin = new Vector2(-500f, 434f);
            listViewportRt.offsetMax = new Vector2(500f, -965f);
            Image listBg = listViewportRt.gameObject.AddComponent<Image>();
            listBg.color = new Color(1f, 1f, 1f, 0.004f);
            listBg.raycastTarget = true;
            listViewportRt.gameObject.AddComponent<RectMask2D>();
            RectTransform listContent = CreateUiRect("BoardListContent", listViewportRt, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, 0f), new Vector2(0f, ListRowCount * 64f));
            ScrollRect scroll = listViewportRt.gameObject.AddComponent<ScrollRect>();
            scroll.viewport = listViewportRt;
            scroll.content = listContent;
            scroll.horizontal = false;
            scroll.vertical = true;
            scroll.movementType = ScrollRect.MovementType.Clamped;
            scroll.scrollSensitivity = 34f;
            scroll.inertia = true;

            for (int i = 0; i < ListRowCount; i++)
            {
                int rank = 4 + i;
                RectTransform rowRt = CreateUiRect("BoardRow" + i, listContent, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -i * 64f), new Vector2(-16f, 56f));
                Image rowBg = rowRt.gameObject.AddComponent<Image>();
                rowBg.sprite = roundSprite;
                rowBg.type = Image.Type.Sliced;
                rowBg.color = Color.white;
                rowBg.raycastTarget = false;

                RectTransform rankRt = CreateUiRect("Rank", rowRt, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(24f, 0f), new Vector2(64f, 44f));
                CreateText(rankRt, rank.ToString(), font, 36, TextAnchor.MiddleCenter, pinkInk, true, false);
                RectTransform nameRt = CreateUiRect("Name", rowRt, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(96f, 0f), new Vector2(420f, 46f));
                Text nameText = CreateText(nameRt, "-", font, 36, TextAnchor.MiddleLeft, darkInk, true, false);
                nameText.resizeTextForBestFit = true;
                nameText.resizeTextMinSize = 18;
                nameText.resizeTextMaxSize = 36;
                RectTransform badgeRt = CreateUiRect("Badge", rowRt, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(524f, 0f), new Vector2(64f, 42f));
                Image badgeBg = badgeRt.gameObject.AddComponent<Image>();
                badgeBg.sprite = roundSprite;
                badgeBg.type = Image.Type.Sliced;
                badgeBg.color = new Color(0.93f, 0.30f, 0.55f, 1f);
                badgeBg.raycastTarget = false;
                RectTransform badgeLabelRt = CreateUiRect("Label", badgeRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
                CreateText(badgeLabelRt, "나", font, 28, TextAnchor.MiddleCenter, white, true, false);
                badgeRt.gameObject.SetActive(false);
                RectTransform rowScoreRt = CreateUiRect("Score", rowRt, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-24f, 0f), new Vector2(300f, 46f));
                CreateText(rowScoreRt, "", font, 36, TextAnchor.MiddleRight, pinkInk, true, false);
            }

            // Pinned own row shown below TOP 20 when my rank is 21+ (same rank number as the header card)
            // v1.1.3: bottom-anchored at 434..490 (the list bottom rises to 500 while it is visible).
            RectTransform pinnedRt = CreateUiRect("BoardPinnedRow", boardRt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 434f), new Vector2(984f, 56f));
            Image pinnedBg = pinnedRt.gameObject.AddComponent<Image>();
            pinnedBg.sprite = roundSprite;
            pinnedBg.type = Image.Type.Sliced;
            pinnedBg.color = new Color(1f, 0.80f, 0.88f, 1f);
            pinnedBg.raycastTarget = false;
            RectTransform pinnedRankRt = CreateUiRect("PinnedRank", pinnedRt, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(24f, 0f), new Vector2(80f, 46f));
            CreateText(pinnedRankRt, "21", font, 38, TextAnchor.MiddleCenter, pinkInk, true, false);
            RectTransform pinnedNameRt = CreateUiRect("PinnedName", pinnedRt, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(112f, 0f), new Vector2(420f, 46f));
            Text pinnedNameText = CreateText(pinnedNameRt, "나", font, 38, TextAnchor.MiddleLeft, darkInk, true, false);
            pinnedNameText.resizeTextForBestFit = true;
            pinnedNameText.resizeTextMinSize = 18;
            pinnedNameText.resizeTextMaxSize = 38;
            RectTransform pinnedBadgeRt = CreateUiRect("PinnedBadge", pinnedRt, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(540f, 0f), new Vector2(64f, 42f));
            Image pinnedBadgeBg = pinnedBadgeRt.gameObject.AddComponent<Image>();
            pinnedBadgeBg.sprite = roundSprite;
            pinnedBadgeBg.type = Image.Type.Sliced;
            pinnedBadgeBg.color = new Color(0.93f, 0.30f, 0.55f, 1f);
            pinnedBadgeBg.raycastTarget = false;
            RectTransform pinnedBadgeLabelRt = CreateUiRect("Label", pinnedBadgeRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(pinnedBadgeLabelRt, "나", font, 28, TextAnchor.MiddleCenter, white, true, false);
            RectTransform pinnedScoreRt = CreateUiRect("PinnedScore", pinnedRt, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-24f, 0f), new Vector2(300f, 46f));
            CreateText(pinnedScoreRt, "", font, 38, TextAnchor.MiddleRight, pinkInk, true, false);
            pinnedRt.gameObject.SetActive(false);

            // Bottom: [다시 달리기] big button / status / hint / nickname + [등록] + 랜덤 (v1.1.3 score-submit flow)
            // v1.1.2 #5: everything lifted by 44px so the nickname input keeps breathing room above the bottom edge.
            RectTransform bHintRt = CreateUiRect("BoardHint", boardRt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 194f), new Vector2(900f, 42f));
            CreateText(bHintRt, "비우면 서버가 랜덤 닉네임 생성 · 최대 16자", font, 30, TextAnchor.MiddleCenter, softInk, false, false);
            RectTransform bStatusRt = CreateUiRect("LeaderboardStatusText", boardRt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 384f), new Vector2(1000f, 40f));
            CreateText(bStatusRt, "", font, 32, TextAnchor.MiddleCenter, new Color(0.72f, 0.25f, 0.45f, 1f), true, false);
            // v1.1.3 (#50095, #50164): the single POST now comes from the [등록] button next to the nickname
            // input; the big button in this row is 다시 달리기 only.
            RectTransform bAgainRt = CreateUiRect("BoardAgainButton", boardRt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 242f), new Vector2(640f, 116f));
            CreateSpriteButton(bAgainRt, buttonSprite, true, new UnityEngine.Events.UnityAction(menu.OnLeaderboardAgain));
            RectTransform bAgainLabelRt = CreateUiRect("Label", bAgainRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(bAgainLabelRt, "다시 달리기", font, 58, TextAnchor.MiddleCenter, white, true, true);
            CreateInputField(boardRt, "BoardNicknameInput", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(40f, 88f), new Vector2(480f, 88f), roundSprite, font, "닉네임 (비우면 랜덤)", new UnityEngine.Events.UnityAction<string>(menu.OnNicknameValueChanged));
            RectTransform bSubmitRt = CreateUiRect("BoardSubmitButton", boardRt, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(532f, 88f), new Vector2(268f, 88f));
            CreateSpriteButton(bSubmitRt, buttonSprite, true, new UnityEngine.Events.UnityAction(menu.OnSubmitScorePressed));
            RectTransform bSubmitLabelRt = CreateUiRect("Label", bSubmitRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(bSubmitLabelRt, "등록", font, 48, TextAnchor.MiddleCenter, white, true, true);
            RectTransform bRandomRt = CreateUiRect("BoardRandomButton", boardRt, new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(812f, 88f), new Vector2(228f, 88f));
            CreateFlatButton(bRandomRt, roundSprite, mintTint, new UnityEngine.Events.UnityAction(menu.OnRandomNickname));
            RectTransform bRandomLabelRt = CreateUiRect("Label", bRandomRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(bRandomLabelRt, "랜덤", font, 42, TextAnchor.MiddleCenter, new Color(0.05f, 0.40f, 0.33f, 1f), true, false);

            // ================================================================ CharacterPanel (v1.1.3, 10 Plumberry characters)
            BuildCharacterPanelUi(safeRoot, menu, font, characters);

            // ================================================================ HelpPanel (v1.1.2 #8, 4-card guide)
            RectTransform helpRt = CreateUiRect("HelpPanel", safeRoot, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Image helpDim = helpRt.gameObject.AddComponent<Image>();
            helpDim.color = new Color(0.20f, 0.13f, 0.28f, 0.55f);

            RectTransform helpCardRt = CreateUiRect("HelpCard", helpRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 10f), new Vector2(940f, 1180f));
            CreatePanelImage(helpCardRt, cardSprite, new Color(1f, 0.985f, 0.99f, 0.99f), true);

            // Header: pink ? badge + 도움말 + counter pill (1 / 4)
            RectTransform helpBadgeRt = CreateUiRect("HelpBadge", helpCardRt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(48f, -36f), new Vector2(84f, 84f));
            Image helpBadge = helpBadgeRt.gameObject.AddComponent<Image>();
            helpBadge.sprite = solidCircleSprite;
            helpBadge.preserveAspect = true;
            helpBadge.color = new Color32(255, 143, 184, 255);
            helpBadge.raycastTarget = false;
            RectTransform helpBadgeLabelRt = CreateUiRect("Label", helpBadgeRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(helpBadgeLabelRt, "?", font, 54, TextAnchor.MiddleCenter, white, true, false);
            RectTransform hTitleRt = CreateUiRect("HelpTitle", helpCardRt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(148f, -42f), new Vector2(320f, 84f));
            CreateText(hTitleRt, "도움말", font, 68, TextAnchor.MiddleLeft, pinkInk, true, false);
            RectTransform hCounterRt = CreateUiRect("HelpCounter", helpCardRt, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-40f, -44f), new Vector2(164f, 64f));
            CreatePanelImage(hCounterRt, roundSprite, mintTint, true);
            RectTransform hCounterTextRt = CreateUiRect("HelpCounterText", hCounterRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(hCounterTextRt, "1 / 4", font, 40, TextAnchor.MiddleCenter, new Color(0.05f, 0.40f, 0.33f, 1f), true, false);

            // Illustration area (4 card images; MenuController shows one at a time)
            RectTransform illusAreaRt = CreateUiRect("HelpIllustration", helpCardRt, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -138f), new Vector2(620f, 360f));
            RectTransform hi1 = CreateUiRect("HelpIllus1", illusAreaRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreatePanelImage(hi1, helpIllus1Sprite, Color.white, false);
            RectTransform hi2 = CreateUiRect("HelpIllus2", illusAreaRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreatePanelImage(hi2, helpIllus2Sprite, Color.white, false);
            RectTransform hi3 = CreateUiRect("HelpIllus3", illusAreaRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreatePanelImage(hi3, helpIllus3Sprite, Color.white, false);
            RectTransform hi3Badge1Rt = CreateUiRect("Badge100", hi3, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-170f, 108f), new Vector2(148f, 54f));
            CreatePanelImage(hi3Badge1Rt, roundSprite, goldColor, true);
            RectTransform hi3Badge1LabelRt = CreateUiRect("Label", hi3Badge1Rt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(hi3Badge1LabelRt, "100%", font, 32, TextAnchor.MiddleCenter, darkInk, true, false);
            RectTransform hi3Badge2Rt = CreateUiRect("BadgeX2", hi3, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(170f, 110f), new Vector2(104f, 54f));
            CreatePanelImage(hi3Badge2Rt, roundSprite, new Color(1f, 0.45f, 0.68f, 1f), true);
            RectTransform hi3Badge2LabelRt = CreateUiRect("Label", hi3Badge2Rt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(hi3Badge2LabelRt, "×2", font, 32, TextAnchor.MiddleCenter, white, true, false);
            RectTransform hi3InvincibleRt = CreateUiRect("Invincible", hi3, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -2f), new Vector2(140f, 50f));
            CreateText(hi3InvincibleRt, "무적", font, 36, TextAnchor.MiddleCenter, new Color(0.86f, 0.24f, 0.48f, 1f), true, false);
            RectTransform hi4 = CreateUiRect("HelpIllus4", illusAreaRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreatePanelImage(hi4, helpIllus4Sprite, Color.white, false);
            RectTransform hi4ScoreRt = CreateUiRect("ScorePill", hi4, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-185f, 132f), new Vector2(220f, 56f));
            CreatePanelImage(hi4ScoreRt, roundSprite, new Color(1f, 1f, 1f, 0.96f), true);
            RectTransform hi4ScoreLabelRt = CreateUiRect("Label", hi4ScoreRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(hi4ScoreLabelRt, "1,280점", font, 36, TextAnchor.MiddleCenter, pinkInk, true, false);
            RectTransform hi4FirstRt = CreateUiRect("First", hi4, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-30f, -30f), new Vector2(110f, 46f));
            CreateText(hi4FirstRt, "1ST", font, 40, TextAnchor.MiddleCenter, white, true, false);
            RectTransform hi4SecondRt = CreateUiRect("Second", hi4, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-148f, -102f), new Vector2(100f, 40f));
            CreateText(hi4SecondRt, "2ND", font, 28, TextAnchor.MiddleCenter, white, true, false);
            RectTransform hi4ThirdRt = CreateUiRect("Third", hi4, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(88f, -112f), new Vector2(100f, 40f));
            CreateText(hi4ThirdRt, "3RD", font, 28, TextAnchor.MiddleCenter, white, true, false);

            // Headline + body + tip pill
            RectTransform hHeadlineRt = CreateUiRect("HelpHeadline", helpCardRt, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -524f), new Vector2(880f, 84f));
            Text helpHeadlineText = CreateText(hHeadlineRt, "손가락으로 좌우로 밀어요", font, 60, TextAnchor.MiddleCenter, darkInk, true, false);
            helpHeadlineText.horizontalOverflow = HorizontalWrapMode.Wrap;
            helpHeadlineText.verticalOverflow = VerticalWrapMode.Overflow;
            RectTransform hBodyRt = CreateUiRect("HelpBody", helpCardRt, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -616f), new Vector2(880f, 200f));
            Text helpBodyText = CreateText(hBodyRt, "손가락을 왼쪽·오른쪽으로 밀면 길이 바뀌어요.\n점프는 위로 스와이프! 설정에서 '톡 치기'로도\n바꿀 수 있어요.", font, 40, TextAnchor.UpperCenter, darkInk, true, false);
            helpBodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            helpBodyText.verticalOverflow = VerticalWrapMode.Overflow;
            helpBodyText.lineSpacing = 1.15f;
            RectTransform hTipRt = CreateUiRect("HelpTip", helpCardRt, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -838f), new Vector2(680f, 66f));
            CreatePanelImage(hTipRt, roundSprite, new Color(0.84f, 0.96f, 0.92f, 1f), true);
            RectTransform hTipTextRt = CreateUiRect("HelpTipText", hTipRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(hTipTextRt, "지금 설정: 위로 스와이프 점프", font, 36, TextAnchor.MiddleCenter, new Color(0.05f, 0.42f, 0.34f, 1f), true, false);

            // Progress dots (active = pink pill, inactive = grey dot)
            RectTransform helpDotsRt = CreateUiRect("HelpDots", helpCardRt, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -918f), new Vector2(300f, 28f));
            for (int i = 0; i < 4; i++)
            {
                RectTransform dotRt = CreateUiRect("HelpDot" + i, helpDotsRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2((i - 1.5f) * 52f, 0f), i == 0 ? new Vector2(52f, 18f) : new Vector2(18f, 18f));
                Image dotImg = dotRt.gameObject.AddComponent<Image>();
                dotImg.sprite = roundSprite;
                dotImg.type = Image.Type.Sliced;
                dotImg.color = i == 0 ? new Color(1f, 0.52f, 0.68f, 1f) : new Color(0.88f, 0.80f, 0.85f, 1f);
                dotImg.raycastTarget = false;
            }

            // Prev / Next buttons (card 4 Next becomes 시작하기)
            RectTransform helpPrevRt = CreateUiRect("HelpPrevButton", helpCardRt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(-214f, 48f), new Vector2(420f, 116f));
            CreateFlatButton(helpPrevRt, roundSprite, new Color(0.96f, 0.92f, 0.95f, 1f), new UnityEngine.Events.UnityAction(menu.OnHelpPrev));
            RectTransform helpPrevIconRt = CreateUiRect("Icon", helpPrevRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-88f, 0f), new Vector2(38f, 38f));
            Image helpPrevIcon = helpPrevIconRt.gameObject.AddComponent<Image>();
            helpPrevIcon.sprite = playSprite;
            helpPrevIcon.preserveAspect = true;
            helpPrevIcon.color = darkInk;
            helpPrevIcon.raycastTarget = false;
            helpPrevIconRt.localRotation = Quaternion.Euler(0f, 0f, 180f);
            RectTransform helpPrevLabelRt = CreateUiRect("Label", helpPrevRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(16f, 4f), Vector2.zero);
            CreateText(helpPrevLabelRt, "이전", font, 58, TextAnchor.MiddleCenter, darkInk, true, false);

            RectTransform helpNextRt = CreateUiRect("HelpNextButton", helpCardRt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(214f, 48f), new Vector2(420f, 116f));
            CreateSpriteButton(helpNextRt, buttonSprite, true, new UnityEngine.Events.UnityAction(menu.OnHelpNext));
            RectTransform helpNextLabelRt = CreateUiRect("HelpNextLabel", helpNextRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(-14f, 4f), Vector2.zero);
            CreateText(helpNextLabelRt, "다음", font, 58, TextAnchor.MiddleCenter, white, true, true);
            RectTransform helpNextIconRt = CreateUiRect("Icon", helpNextRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(104f, 0f), new Vector2(36f, 36f));
            Image helpNextIcon = helpNextIconRt.gameObject.AddComponent<Image>();
            helpNextIcon.sprite = playSprite;
            helpNextIcon.preserveAspect = true;
            helpNextIcon.color = white;
            helpNextIcon.raycastTarget = false;

            // Initial visibility: Ready
            ui.readyPanel.SetActive(true);
            ui.pausePanel.SetActive(false);
            ui.gameOverPanel.SetActive(false);
            ui.pauseButton.gameObject.SetActive(false);
            settingsRt.gameObject.SetActive(false);
            boardRt.gameObject.SetActive(false);
            helpRt.gameObject.SetActive(false);
            return ui;
        }

        // ------------------------------------------------------------------ character select board (v1.1.3)

        /// <summary>Top-left anchored rect whose position is given in the 1080x1920 reference coordinates
        /// (absolute y from the top of the screen; the safe-top reference inset is 120px).</summary>
        private static RectTransform CreateAbsRect(string name, Transform parent, float x, float absTop, float width, float height)
        {
            return CreateUiRect(name, parent, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f),
                new Vector2(x, -(absTop - SafeTopRef)), new Vector2(width, height));
        }

        /// <summary>Rect centered on (cx, absCy) in the 1080x1920 reference coordinates.</summary>
        private static RectTransform CreateAbsCenterRect(string name, Transform parent, float cx, float absCy, float width, float height)
        {
            return CreateUiRect(name, parent, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0.5f, 0.5f),
                new Vector2(cx, -(absCy - SafeTopRef)), new Vector2(width, height));
        }

        /// <summary>
        /// Builds the 10-character Plumberry board (confirmed mockup 01, v1.1.3). Added before HelpPanel so the
        /// help guide still draws on top of it (first run: character select → help → title).
        /// All coordinates are the 1080x1920 reference values of downloads/unity-game-test-v1.1.3-mockup.
        /// </summary>
        private static void BuildCharacterPanelUi(Transform safeRoot, MenuController menu, Font font, KikiAssets[] characters)
        {
            Sprite chCardSprite = AssetDatabase.LoadAssetAtPath<Sprite>(TexturesFolder + "/WhiteCard.png");
            Sprite chRoundSprite = AssetDatabase.LoadAssetAtPath<Sprite>(TexturesFolder + "/WhiteRoundRect.png");
            Sprite chButtonSprite = AssetDatabase.LoadAssetAtPath<Sprite>(TexturesFolder + "/ButtonGradient.png");
            Sprite chRibbonSprite = AssetDatabase.LoadAssetAtPath<Sprite>(TexturesFolder + "/RibbonPill.png");
            Sprite chPlaySprite = AssetDatabase.LoadAssetAtPath<Sprite>(TexturesFolder + "/PlayTriangle.png");
            Sprite chCircleSprite = AssetDatabase.LoadAssetAtPath<Sprite>(TexturesFolder + "/CircleButton.png");
            Sprite chSolidCircleSprite = AssetDatabase.LoadAssetAtPath<Sprite>(TexturesFolder + "/SolidCircle.png");
            Sprite chPanelBg = AssetDatabase.LoadAssetAtPath<Sprite>(TexturesFolder + "/CharacterPanelBg.png");

            Color chWhite = new Color(1f, 1f, 1f, 1f);
            Color chDarkInk = new Color(0.36f, 0.25f, 0.33f, 1f);
            Color chPinkInk = new Color(0.93f, 0.30f, 0.55f, 1f);
            Color chSoftInk = new Color(0.52f, 0.44f, 0.50f, 1f);
            Color chMintInk = new Color(0.05f, 0.40f, 0.33f, 1f);
            Color chGold = new Color(1f, 0.84f, 0.35f, 1f);
            Color chPinkRing = new Color(1f, 0.56f, 0.72f, 1f);
            Color chMintPill = new Color32(221, 247, 238, 255);
            Color chLightPink = new Color(1f, 0.87f, 0.93f, 1f);
            Color chLinePink = new Color(0.93f, 0.62f, 0.74f, 0.45f);

            Sprite[] chPortraits = new Sprite[CharacterCatalog.Count];
            for (int pi = 0; pi < CharacterCatalog.Count; pi++)
            {
                chPortraits[pi] = (characters != null && pi < characters.Length && characters[pi] != null) ? characters[pi].portrait : null;
            }
            menu.characterPortraits = chPortraits;

            RectTransform chPanelRt = CreateUiRect("CharacterPanel", safeRoot, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Image chPanelBgImage = chPanelRt.gameObject.AddComponent<Image>();
            chPanelBgImage.sprite = chPanelBg;
            chPanelBgImage.type = Image.Type.Simple;
            chPanelBgImage.color = chWhite;
            chPanelBgImage.raycastTarget = true;

            // ---- header
            RectTransform chTitleRt = CreateAbsCenterRect("CharacterTitle", chPanelRt, 540f, 192f, 980f, 90f);
            Text chTitle = CreateText(chTitleRt, "함께 달릴 친구 선택!", font, 68, TextAnchor.MiddleCenter, chPinkInk, true, false);
            chTitle.horizontalOverflow = HorizontalWrapMode.Overflow;
            Outline chTitleOutline = chTitleRt.gameObject.AddComponent<Outline>();
            chTitleOutline.effectColor = new Color(1f, 1f, 1f, 0.95f);
            chTitleOutline.effectDistance = new Vector2(3f, -3f);

            RectTransform chSub1Rt = CreateAbsCenterRect("CharacterSub1", chPanelRt, 540f, 248f, 1020f, 30f);
            CreateText(chSub1Rt, "처음 실행하면 이 화면이 먼저 떠요 · 10마리 중 한 마리를 골라 주세요", font, 19, TextAnchor.MiddleCenter, chSoftInk, false, false);
            RectTransform chSub2Rt = CreateAbsCenterRect("CharacterSub2", chPanelRt, 540f, 274f, 1020f, 30f);
            CreateText(chSub2Rt, "타이틀·설정의 '캐릭터' 버튼으로 언제든 다시 열 수 있어요 (다시 열면 오른쪽 X로 닫기)", font, 19, TextAnchor.MiddleCenter, chSoftInk, false, false);

            CreateCloseButton(chPanelRt, "CharacterCloseButton", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f),
                new Vector2(-48f, -30f), new Vector2(70f, 70f), chCircleSprite, new UnityEngine.Events.UnityAction(menu.OnCloseCharacterSelect));

            // ---- preview card
            RectTransform chPreviewRt = CreateAbsRect("CharacterPreviewCard", chPanelRt, 42f, 294f, 996f, 432f);
            CreatePanelImage(chPreviewRt, chCardSprite, new Color(1f, 1f, 1f, 0.97f), true);

            RectTransform chPortraitFrameRt = CreateAbsRect("CharacterPortraitFrame", chPanelRt, 69f, 324f, 370f, 370f);
            Image chPortraitGold = chPortraitFrameRt.gameObject.AddComponent<Image>();
            chPortraitGold.sprite = chRoundSprite;
            chPortraitGold.type = Image.Type.Sliced;
            chPortraitGold.color = chGold;
            chPortraitGold.raycastTarget = false;
            RectTransform chPortraitPinkRt = CreateUiRect("PinkRing", chPortraitFrameRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            chPortraitPinkRt.offsetMin = new Vector2(4.5f, 4.5f);
            chPortraitPinkRt.offsetMax = new Vector2(-4.5f, -4.5f);
            Image chPortraitPink = chPortraitPinkRt.gameObject.AddComponent<Image>();
            chPortraitPink.sprite = chRoundSprite;
            chPortraitPink.type = Image.Type.Sliced;
            chPortraitPink.color = chPinkRing;
            chPortraitPink.raycastTarget = false;

            RectTransform chPortraitMaskRt = CreateUiRect("CharacterPortrait", chPortraitFrameRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            chPortraitMaskRt.offsetMin = new Vector2(9f, 9f);
            chPortraitMaskRt.offsetMax = new Vector2(-9f, -9f);
            Image chPortraitMaskImg = chPortraitMaskRt.gameObject.AddComponent<Image>();
            chPortraitMaskImg.sprite = chRoundSprite;
            chPortraitMaskImg.type = Image.Type.Sliced;
            chPortraitMaskImg.color = chWhite;
            chPortraitMaskImg.raycastTarget = false;
            Mask chPortraitMask = chPortraitMaskRt.gameObject.AddComponent<Mask>();
            chPortraitMask.showMaskGraphic = true;
            RectTransform chPortraitArtRt = CreateUiRect("CharacterPortraitArt", chPortraitMaskRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Image chPortraitArt = chPortraitArtRt.gameObject.AddComponent<Image>();
            chPortraitArt.sprite = chPortraits[0];
            chPortraitArt.type = Image.Type.Simple;
            chPortraitArt.color = chWhite;
            chPortraitArt.raycastTarget = false;

            RectTransform chDefaultBadgeRt = CreateAbsRect("CharacterDefaultBadge", chPanelRt, 96f, 351f, 93f, 39f);
            CreatePanelImage(chDefaultBadgeRt, chRibbonSprite, chGold, true);
            RectTransform chDefaultBadgeLabelRt = CreateUiRect("Label", chDefaultBadgeRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(chDefaultBadgeLabelRt, "기본", font, 24, TextAnchor.MiddleCenter, chDarkInk, true, false);

            RectTransform chNameRt = CreateUiRect("CharacterName", chPanelRt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(471f, -(372f - SafeTopRef)), new Vector2(420f, 110f));
            CreateText(chNameRt, "키키", font, 87, TextAnchor.MiddleLeft, chDarkInk, true, false);

            RectTransform chSpeciesChipRt = CreateUiRect("CharacterSpeciesChip", chPanelRt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(671f, -(372f - SafeTopRef)), new Vector2(140f, 45f));
            CreatePanelImage(chSpeciesChipRt, chRoundSprite, chMintPill, true);
            RectTransform chSpeciesRt = CreateUiRect("CharacterSpecies", chSpeciesChipRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(chSpeciesRt, "토끼", font, 26, TextAnchor.MiddleCenter, chMintInk, true, false);

            RectTransform chTaglineRt = CreateUiRect("CharacterTagline", chPanelRt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(471f, -(462f - SafeTopRef)), new Vector2(540f, 48f));
            CreateText(chTaglineRt, "용감하고 장난기 많은 토끼", font, 32, TextAnchor.MiddleLeft, chDarkInk, true, false);

            RectTransform chFlavorRt = CreateUiRect("CharacterFlavor", chPanelRt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(471f, -(501f - SafeTopRef)), new Vector2(540f, 40f));
            CreateText(chFlavorRt, "가방엔 당근 간식이 가득!", font, 24, TextAnchor.MiddleLeft, chSoftInk, false, false);

            RectTransform chDividerRt = CreateAbsRect("CharacterDivider", chPanelRt, 471f, 534f, 520f, 2f);
            CreateSolidImage(chDividerRt, chLinePink);

            RectTransform chTipRt = CreateUiRect("CharacterTip", chPanelRt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(471f, -(564f - SafeTopRef)), new Vector2(560f, 36f));
            CreateText(chTipRt, "다른 친구를 누르면 여기에 크게 보여요", font, 20, TextAnchor.MiddleLeft, chSoftInk, false, false);

            RectTransform chSelectedTagRt = CreateUiRect("CharacterSelectedTag", chPanelRt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(471f, -(603f - SafeTopRef)), new Vector2(222f, 45f));
            CreatePanelImage(chSelectedTagRt, chRoundSprite, chLightPink, true);
            RectTransform chSelectedTagLabelRt = CreateUiRect("Label", chSelectedTagRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(chSelectedTagLabelRt, "지금 선택한 친구", font, 22, TextAnchor.MiddleCenter, chPinkInk, true, false);

            // ---- grid header
            RectTransform chGridLabelRt = CreateUiRect("CharacterGridLabel", chPanelRt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
                new Vector2(42f, -(762f - SafeTopRef)), new Vector2(400f, 40f));
            CreateText(chGridLabelRt, "친구 10마리", font, 30, TextAnchor.MiddleLeft, chDarkInk, true, false);
            RectTransform chGridHintRt = CreateUiRect("CharacterGridHint", chPanelRt, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0.5f),
                new Vector2(-42f, -(762f - SafeTopRef)), new Vector2(400f, 40f));
            CreateText(chGridHintRt, "탭해서 선택", font, 26, TextAnchor.MiddleRight, chPinkInk, true, false);

            // ---- 2 x 5 tiles
            const float tileSize = 189f;
            const float tileGap = 15.75f;
            const float tileX0 = 36f;
            const float tileRow0 = 786f;
            const float tileRowStep = 258f;
            for (int i = 0; i < CharacterCatalog.Count; i++)
            {
                CharacterCatalog.Entry chEntry = CharacterCatalog.All[i];
                int col = i % 5;
                int row = i / 5;
                float tx = tileX0 + col * (tileSize + tileGap);
                float ty = tileRow0 + row * tileRowStep;

                // Selection ring behind the tile: gold +7.5px, pink inner 3.75px
                RectTransform chRingRt = CreateAbsRect("CharacterTileRing" + i, chPanelRt, tx - 7.5f, ty - 7.5f, tileSize + 15f, tileSize + 15f);
                Image chRingGold = chRingRt.gameObject.AddComponent<Image>();
                chRingGold.sprite = chRoundSprite;
                chRingGold.type = Image.Type.Sliced;
                chRingGold.color = chGold;
                chRingGold.raycastTarget = false;
                RectTransform chRingPinkRt = CreateUiRect("Pink", chRingRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
                chRingPinkRt.offsetMin = new Vector2(3.75f, 3.75f);
                chRingPinkRt.offsetMax = new Vector2(-3.75f, -3.75f);
                Image chRingPink = chRingPinkRt.gameObject.AddComponent<Image>();
                chRingPink.sprite = chRoundSprite;
                chRingPink.type = Image.Type.Sliced;
                chRingPink.color = chPinkRing;
                chRingPink.raycastTarget = false;
                chRingRt.gameObject.SetActive(false);

                // Tile button (portrait masked to the rounded tile)
                RectTransform chTileRt = CreateAbsRect("CharacterTile" + i, chPanelRt, tx, ty, tileSize, tileSize);
                Image chTileBase = chTileRt.gameObject.AddComponent<Image>();
                chTileBase.sprite = chRoundSprite;
                chTileBase.type = Image.Type.Sliced;
                chTileBase.color = chWhite;
                chTileBase.raycastTarget = true;
                Mask chTileMask = chTileRt.gameObject.AddComponent<Mask>();
                chTileMask.showMaskGraphic = true;
                Button chTileButton = chTileRt.gameObject.AddComponent<Button>();
                chTileButton.targetGraphic = chTileBase;
                ConfigureButtonColors(chTileButton);
                if (chPortraits[i] != null)
                {
                    RectTransform chTileArtRt = CreateUiRect("Art", chTileRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
                    Image chTileArt = chTileArtRt.gameObject.AddComponent<Image>();
                    chTileArt.sprite = chPortraits[i];
                    chTileArt.type = Image.Type.Simple;
                    chTileArt.preserveAspect = false;
                    chTileArt.color = chWhite;
                    chTileArt.raycastTarget = false;
                }
                else
                {
                    // Fallback when the concept portrait is missing: tinted tile + the name label below.
                    chTileBase.color = new Color(1f, 0.87f, 0.92f, 1f);
                }

                RectTransform chTileNameRt = CreateUiRect("CharacterTileName" + i, chPanelRt, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0.5f, 0.5f),
                    new Vector2(tx + tileSize * 0.5f, -(ty + tileSize + 31.5f - SafeTopRef)), new Vector2(200f, 40f));
                CreateText(chTileNameRt, chEntry.displayName, font, 28, TextAnchor.MiddleCenter, chDarkInk, true, false);

                // Selected check badge at the tile's top-right corner
                RectTransform chCheckRt = CreateAbsRect("CharacterTileCheck" + i, chPanelRt, tx + tileSize - 51f, ty + 19f, 42f, 42f);
                Image chCheckBg = chCheckRt.gameObject.AddComponent<Image>();
                chCheckBg.sprite = chSolidCircleSprite;
                chCheckBg.preserveAspect = true;
                chCheckBg.color = chPinkRing;
                chCheckBg.raycastTarget = false;
                RectTransform chCheckShortRt = CreateUiRect("CheckShort", chCheckRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-6f, -1f), new Vector2(14f, 5f));
                chCheckShortRt.localRotation = Quaternion.Euler(0f, 0f, 45f);
                CreateSolidImage(chCheckShortRt, chWhite);
                RectTransform chCheckLongRt = CreateUiRect("CheckLong", chCheckRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(2f, 1f), new Vector2(22f, 5f));
                chCheckLongRt.localRotation = Quaternion.Euler(0f, 0f, -45f);
                CreateSolidImage(chCheckLongRt, chWhite);
                chCheckRt.gameObject.SetActive(false);
            }

            // ---- tip pill / summary / start button / note
            RectTransform chTipPillRt = CreateAbsCenterRect("CharacterTipPill", chPanelRt, 540f, 1354f, 620f, 52f);
            CreatePanelImage(chTipPillRt, chRoundSprite, chMintPill, true);
            RectTransform chTipPillLabelRt = CreateUiRect("Label", chTipPillRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(chTipPillLabelRt, "마음에 드는 친구를 탭하면 위 카드에 크게 보여요", font, 24, TextAnchor.MiddleCenter, chMintInk, true, false);

            RectTransform chSummaryRt = CreateAbsCenterRect("CharacterSummary", chPanelRt, 540f, 1443f, 1020f, 44f);
            CreateText(chSummaryRt, "선택한 친구 · 키키 (토끼 · 기본)", font, 26, TextAnchor.MiddleCenter, chPinkInk, true, false);

            RectTransform chStartRt = CreateAbsRect("CharacterStartButton", chPanelRt, 66f, 1503f, 948f, 168f);
            CreateSpriteButton(chStartRt, chButtonSprite, true, new UnityEngine.Events.UnityAction(menu.OnCharacterStart));
            RectTransform chStartLabelRt = CreateUiRect("Label", chStartRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), new Vector2(-24f, 4f), Vector2.zero);
            Text chStartLabel = CreateText(chStartLabelRt, "이 친구로 시작하기", font, 63, TextAnchor.MiddleCenter, chWhite, true, true);
            chStartLabel.horizontalOverflow = HorizontalWrapMode.Overflow;
            Outline chStartOutline = chStartLabelRt.gameObject.AddComponent<Outline>();
            chStartOutline.effectColor = new Color(0.88f, 0.45f, 0.62f, 0.9f);
            chStartOutline.effectDistance = new Vector2(3f, -3f);
            RectTransform chChevronRt = CreateUiRect("Chevron", chStartRt, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-80f, 0f), new Vector2(52f, 52f));
            Image chChevron = chChevronRt.gameObject.AddComponent<Image>();
            chChevron.sprite = chPlaySprite;
            chChevron.preserveAspect = true;
            chChevron.color = chWhite;
            chChevron.raycastTarget = false;
            chChevronRt.localRotation = Quaternion.Euler(0f, 0f, -90f);

            RectTransform chNoteRt = CreateAbsCenterRect("CharacterNote", chPanelRt, 540f, 1710f, 1020f, 36f);
            CreateText(chNoteRt, "처음 한 번 고르면 끝 · 언제든 타이틀의 '캐릭터' 버튼에서 바꿀 수 있어요", font, 20, TextAnchor.MiddleCenter, chSoftInk, false, false);

            chPanelRt.gameObject.SetActive(false);
        }

        private const int ListRowCount = 17;

        private static void CreatePodiumEntry(Transform parent, int place, float x, float medalTopY, float medalSize,
            float nameTopY, float nameHeight, float scoreTopY, float scoreHeight, float boxHeight, Color tint,
            string boxLabel, int boxFontSize, Sprite circleSprite, Sprite roundSprite, Font font, Color darkInk, Color pinkInk)
        {
            RectTransform medalRt = CreateUiRect("PodiumMedal" + place, parent, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(x, medalTopY), new Vector2(medalSize, medalSize));
            Image medal = medalRt.gameObject.AddComponent<Image>();
            medal.sprite = circleSprite;
            medal.preserveAspect = true;
            medal.color = tint;
            medal.raycastTarget = false;
            RectTransform medalNumRt = CreateUiRect("Place", medalRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(medalNumRt, place.ToString(), font, Mathf.RoundToInt(medalSize * 0.46f), TextAnchor.MiddleCenter, Color.white, true, false);

            RectTransform nameRt = CreateUiRect("PodiumName" + place, parent, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(x, nameTopY), new Vector2(360f, nameHeight));
            Text nameText = CreateText(nameRt, "아직 없음", font, place == 1 ? 42 : 38, TextAnchor.MiddleCenter, darkInk, true, false);
            nameText.resizeTextForBestFit = true;
            nameText.resizeTextMinSize = 18;
            nameText.resizeTextMaxSize = place == 1 ? 42 : 38;
            RectTransform scoreRt = CreateUiRect("PodiumScore" + place, parent, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(x, scoreTopY), new Vector2(320f, scoreHeight));
            CreateText(scoreRt, "-점", font, place == 1 ? 36 : 32, TextAnchor.MiddleCenter, pinkInk, true, false);

            // Podium box anchored to the container bottom (container is 500 tall).
            RectTransform boxRt = CreateUiRect("PodiumBox" + place, parent, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(x, 0f), new Vector2(place == 1 ? 300f : 280f, boxHeight));
            Image box = boxRt.gameObject.AddComponent<Image>();
            box.sprite = roundSprite;
            box.type = Image.Type.Sliced;
            box.color = tint;
            box.raycastTarget = false;
            RectTransform boxLabelRt = CreateUiRect("Label", boxRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(boxLabelRt, boxLabel, font, boxFontSize, TextAnchor.MiddleCenter, Color.white, true, false);
        }

        private static Image CreatePanelImage(RectTransform rt, Sprite sprite, Color color, bool sliced)
        {
            Image image = rt.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
            image.color = color;
            image.raycastTarget = false;
            return image;
        }

        private static Button CreateFlatButton(RectTransform rt, Sprite sprite, Color color, UnityEngine.Events.UnityAction onClick)
        {
            Image image = rt.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.type = Image.Type.Sliced;
            image.color = color;
            image.raycastTarget = true;
            Button button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            ConfigureButtonColors(button);
            if (onClick != null)
            {
                UnityEventTools.AddPersistentListener(button.onClick, onClick);
            }
            return button;
        }

        private static Button CreateCloseButton(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 pos, Vector2 size, Sprite circleSprite, UnityEngine.Events.UnityAction onClick)
        {
            RectTransform rt = CreateUiRect(name, parent, anchorMin, anchorMax, pivot, pos, size);
            Image img = rt.gameObject.AddComponent<Image>();
            img.sprite = circleSprite;
            img.preserveAspect = true;
            img.color = Color.white;
            img.raycastTarget = true;
            Button button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = img;
            ConfigureButtonColors(button);
            if (onClick != null)
            {
                UnityEventTools.AddPersistentListener(button.onClick, onClick);
            }
            RectTransform barA = CreateUiRect("BarA", rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size.x * 0.42f, Mathf.Max(6f, size.x * 0.085f)));
            barA.localRotation = Quaternion.Euler(0f, 0f, 45f);
            CreateSolidImage(barA, new Color32(255, 120, 165, 255));
            RectTransform barB = CreateUiRect("BarB", rt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(size.x * 0.42f, Mathf.Max(6f, size.x * 0.085f)));
            barB.localRotation = Quaternion.Euler(0f, 0f, -45f);
            CreateSolidImage(barB, new Color32(255, 120, 165, 255));
            return button;
        }

        private static SwitchToggle CreateToggle(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 pos, Vector2 size, Sprite roundSprite, Sprite circleSprite, UnityEngine.Events.UnityAction onClick)
        {
            RectTransform rt = CreateUiRect(name, parent, anchorMin, anchorMax, pivot, pos, size);
            Image track = rt.gameObject.AddComponent<Image>();
            track.sprite = roundSprite;
            track.type = Image.Type.Sliced;
            track.color = new Color32(255, 143, 184, 255);
            track.raycastTarget = true;
            Button button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = track;
            ConfigureButtonColors(button);
            if (onClick != null)
            {
                UnityEventTools.AddPersistentListener(button.onClick, onClick);
            }
            float knobSize = Mathf.Max(8f, size.y - 14f);
            RectTransform knobRt = CreateUiRect("Knob", rt, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(size.x - knobSize * 0.5f - 7f, 0f), new Vector2(knobSize, knobSize));
            Image knobImg = knobRt.gameObject.AddComponent<Image>();
            knobImg.sprite = circleSprite;
            knobImg.preserveAspect = true;
            knobImg.color = Color.white;
            knobImg.raycastTarget = false;
            SwitchToggle sw = rt.gameObject.AddComponent<SwitchToggle>();
            sw.SetOn(true);
            return sw;
        }

        private static Slider CreateSlider(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 pos, Vector2 size, Sprite roundSprite, Sprite circleSprite, UnityEngine.Events.UnityAction<float> onChanged)
        {
            RectTransform rt = CreateUiRect(name, parent, anchorMin, anchorMax, pivot, pos, size);
            Image bg = rt.gameObject.AddComponent<Image>();
            bg.sprite = roundSprite;
            bg.type = Image.Type.Sliced;
            bg.color = new Color32(246, 224, 236, 255);
            bg.raycastTarget = true;

            RectTransform fillArea = CreateUiRect("Fill Area", rt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            fillArea.offsetMin = new Vector2(7f, 8f);
            fillArea.offsetMax = new Vector2(-7f, -8f);
            RectTransform fillRt = CreateUiRect("Fill", fillArea, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            Image fill = fillRt.gameObject.AddComponent<Image>();
            fill.sprite = roundSprite;
            fill.type = Image.Type.Sliced;
            fill.color = new Color32(255, 143, 184, 255);
            fill.raycastTarget = false;

            RectTransform handleArea = CreateUiRect("Handle Slide Area", rt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            handleArea.offsetMin = Vector2.zero;
            handleArea.offsetMax = Vector2.zero;
            float handleSize = Mathf.Max(28f, size.y + 10f);
            RectTransform handleRt = CreateUiRect("Handle", handleArea, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(handleSize, 0f));
            Image handle = handleRt.gameObject.AddComponent<Image>();
            handle.sprite = circleSprite;
            handle.preserveAspect = true;
            handle.color = Color.white;
            handle.raycastTarget = true;

            Slider slider = rt.gameObject.AddComponent<Slider>();
            slider.fillRect = fillRt;
            slider.handleRect = handleRt;
            slider.targetGraphic = handle;
            slider.direction = Slider.Direction.LeftToRight;
            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.wholeNumbers = false;
            ColorBlock cb = slider.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = Color.white;
            cb.pressedColor = Color.white;
            cb.selectedColor = Color.white;
            cb.disabledColor = new Color(0.80f, 0.80f, 0.84f, 0.85f);
            cb.fadeDuration = 0.08f;
            slider.colors = cb;
            if (onChanged != null)
            {
                UnityEventTools.AddPersistentListener(slider.onValueChanged, onChanged);
            }
            return slider;
        }

        private static InputField CreateInputField(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 pos, Vector2 size, Sprite roundSprite, Font font, string placeholderText, UnityEngine.Events.UnityAction<string> onChanged)
        {
            RectTransform rt = CreateUiRect(name, parent, anchorMin, anchorMax, pivot, pos, size);
            Image bg = rt.gameObject.AddComponent<Image>();
            bg.sprite = roundSprite;
            bg.type = Image.Type.Sliced;
            bg.color = Color.white;
            bg.raycastTarget = true;

            RectTransform phRt = CreateUiRect("Placeholder", rt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            phRt.offsetMin = new Vector2(22f, 8f);
            phRt.offsetMax = new Vector2(-22f, -8f);
            Text ph = CreateText(phRt, placeholderText, font, 34, TextAnchor.MiddleLeft, new Color(0.62f, 0.55f, 0.60f, 0.9f), false, false);

            RectTransform textRt = CreateUiRect("Text", rt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            textRt.offsetMin = new Vector2(22f, 8f);
            textRt.offsetMax = new Vector2(-22f, -8f);
            Text text = CreateText(textRt, "", font, 42, TextAnchor.MiddleLeft, new Color(0.36f, 0.26f, 0.34f, 1f), false, false);

            InputField field = rt.gameObject.AddComponent<InputField>();
            field.textComponent = text;
            field.placeholder = ph;
            field.characterLimit = SettingsStore.NicknameMaxLength;
            field.contentType = InputField.ContentType.Standard;
            field.lineType = InputField.LineType.SingleLine;
            field.targetGraphic = bg;
            ColorBlock cb = field.colors;
            cb.normalColor = Color.white;
            cb.highlightedColor = Color.white;
            cb.pressedColor = Color.white;
            cb.selectedColor = Color.white;
            cb.disabledColor = new Color(0.85f, 0.85f, 0.88f, 0.85f);
            cb.fadeDuration = 0.08f;
            field.colors = cb;
            if (onChanged != null)
            {
                UnityEventTools.AddPersistentListener(field.onValueChanged, onChanged);
            }
            return field;
        }

        private static void CreateSolidImage(RectTransform rt, Color color)
        {
            Image image = rt.gameObject.AddComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
        }

        private static Button CreateSpriteButton(RectTransform rt, Sprite sprite, bool sliced, UnityEngine.Events.UnityAction onClick)
        {
            Image image = rt.gameObject.AddComponent<Image>();
            image.sprite = sprite;
            image.type = sliced ? Image.Type.Sliced : Image.Type.Simple;
            image.color = Color.white;
            image.raycastTarget = true;

            Button button = rt.gameObject.AddComponent<Button>();
            button.targetGraphic = image;
            ConfigureButtonColors(button);
            if (onClick != null)
            {
                UnityEventTools.AddPersistentListener(button.onClick, onClick);
            }
            return button;
        }

        private static void ConfigureButtonColors(Button button)
        {
            ColorBlock colors = button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, 0.98f, 0.94f, 1f);
            colors.pressedColor = new Color(0.90f, 0.86f, 0.92f, 1f);
            colors.selectedColor = Color.white;
            colors.fadeDuration = 0.08f;
            button.colors = colors;
        }

        private static RectTransform CreateUiRect(
            string name, Transform parent,
            Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
            Vector2 anchoredPosition, Vector2 sizeDelta)
        {
            GameObject go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = anchorMin;
            rt.anchorMax = anchorMax;
            rt.pivot = pivot;
            rt.anchoredPosition = anchoredPosition;
            rt.sizeDelta = sizeDelta;
            return rt;
        }

        private static Text CreateText(RectTransform rt, string text, Font font, int fontSize, TextAnchor alignment,
            Color color, bool bold, bool shadow)
        {
            Text label = rt.gameObject.AddComponent<Text>();
            label.font = font;
            label.fontSize = fontSize;
            label.alignment = alignment;
            label.color = color;
            label.text = text;
            label.raycastTarget = false;
            label.supportRichText = false;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Overflow;
            label.fontStyle = bold ? FontStyle.Bold : FontStyle.Normal;
            if (shadow)
            {
                Shadow shadowEffect = rt.gameObject.AddComponent<Shadow>();
                shadowEffect.effectColor = new Color(0.25f, 0.10f, 0.25f, 0.45f);
                shadowEffect.effectDistance = new Vector2(2f, -3f);
            }
            return label;
        }

        // ------------------------------------------------------------------ build & screenshots

        private static bool BuildApk()
        {
            string projectRoot = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            string outputPath = Path.Combine(projectRoot, "builds", "Android.apk");
            Directory.CreateDirectory(Path.GetDirectoryName(outputPath));

            BuildPlayerOptions options = new BuildPlayerOptions
            {
                scenes = new[] { ScenePath },
                locationPathName = outputPath,
                target = BuildTarget.Android,
                options = BuildOptions.None
            };

            BuildReport report = BuildPipeline.BuildPlayer(options);
            BuildSummary summary = report.summary;

            if (summary.result != BuildResult.Succeeded)
            {
                Debug.LogError("[NeonRunnerBuilder] Android build failed. result=" + summary.result
                    + ", errors=" + summary.totalErrors + ", output=" + summary.outputPath);
                return false;
            }

            Debug.Log("[NeonRunnerBuilder] Android build succeeded. apk=" + outputPath
                + ", size=" + summary.totalSize + " bytes, time=" + summary.totalTime);
            return true;
        }

        /// <summary>
        /// Optional in-editor capture: renders 3 frames (title / running / collision) through Camera.Render()
        /// into RenderTextures. If the editor has no graphics device (NullGfxDevice) the frames come back black
        /// and are discarded; the build is never failed by capture problems.
        /// </summary>
        private static void TryCaptureScreenshots(SceneRefs refs)
        {
            try
            {
                if (refs == null || refs.cam == null || refs.canvas == null)
                {
                    return;
                }

                string dir = Path.Combine(Path.GetFullPath(Path.Combine(Application.dataPath, "..")), "builds", "screenshots");
                Directory.CreateDirectory(dir);

                const int width = 1080;
                const int height = 1920;

                // v1.1.3: simulate a device with status bar (40dp = 120px) + 3-button nav (48dp = 144px) insets so
                // every capture shows the real 1656px SafeArea instead of the editor's full-screen 1920px.
                // Value comes from KIKI_CAPTURE_SAFEAREA env or the -kikiCaptureSafeArea command-line argument
                // (game-ci forwards only its own env list, so build.yml passes it via customParameters).
                string insetRaw = GetEnvOr("KIKI_CAPTURE_SAFEAREA", GetCommandLineArg("-kikiCaptureSafeArea"));
                bool safeAreaOverridden = false;
                if (!string.IsNullOrEmpty(insetRaw))
                {
                    string[] insetParts = insetRaw.Split(',');
                    int topInset;
                    int bottomInset;
                    if (insetParts.Length == 2
                        && int.TryParse(insetParts[0].Trim(), out topInset)
                        && int.TryParse(insetParts[1].Trim(), out bottomInset)
                        && topInset >= 0 && bottomInset >= 0 && topInset + bottomInset < height)
                    {
                        SafeAreaFitter.EditorScreenSizeOverride = new Vector2(width, height);
                        SafeAreaFitter.EditorSafeAreaOverride = new Rect(0f, bottomInset, width, height - topInset - bottomInset);
                        SafeAreaFitter.ApplyAll();
                        safeAreaOverridden = true;
                        Debug.Log("[NeonRunnerBuilder] Capture SafeArea override top=" + topInset + " bottom=" + bottomInset
                            + " → SafeArea height " + (height - topInset - bottomInset));
                    }
                    else
                    {
                        Debug.LogWarning("[NeonRunnerBuilder] Ignoring invalid capture SafeArea inset '" + insetRaw + "' (expected \"top,bottom\" px).");
                    }
                }

                Canvas canvas = refs.canvas;
                canvas.renderMode = RenderMode.ScreenSpaceCamera;
                canvas.worldCamera = refs.cam;
                canvas.planeDistance = 1f;

                RenderTexture rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32);
                rt.antiAliasing = 1;
                RenderTexture previousTarget = refs.cam.targetTexture;
                RenderTexture previousActive = RenderTexture.active;
                refs.cam.targetTexture = rt;

                // Warm-up render: the very first URP render in batch/edit mode can come out dark while
                // shader variants and the ambient probe are still compiling. Discard this frame.
                refs.cam.Render();
                refs.cam.Render();

                List<GameObject> tempObjects = new List<GameObject>();
                GameObject cratePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabsFolder + "/ObstacleCrate.prefab");
                GameObject conePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabsFolder + "/ObstacleCone.prefab");
                GameObject coinPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabsFolder + "/Coin.prefab");

                // Phase chosen so the road ahead visibly sweeps left and descends downhill (see TrackCurve).
                const float capturePhase = 70f;

                // 1) Title (Ready): front camera showing Kiki's face + title backdrop (trees/rainbow/hills).
                TrackCurve.DebugPhase = 0f;
                ApplyWorldCurveNow();
                refs.player.transform.position = TrackCurve.ToWorld(0f, 0f, 0f);
                refs.gameManager.EditorCaptureSetState(GameState.Ready, 3, 0, 0, 0f, false);
                refs.cameraController.EditorCapturePose(GameState.Ready, 0f, 0f, 0f);
                SampleClip(refs, refs.idleClip, 0.8f);
                RenderToPng(refs.cam, rt, width, height, Path.Combine(dir, "01_title.png"));

                // 2) Running: chase camera behind Kiki on the curved road + downhill + dust + fever gauge 72%,
                //    rainbow aura behind Kiki, jump hint at the bottom, crate face upright.
                TrackCurve.DebugPhase = capturePhase;
                ApplyWorldCurveNow();
                refs.player.transform.position = TrackCurve.ToWorld(0f, 0f, 0f);
                refs.gameManager.EditorCaptureSetState(GameState.Playing, 3, 7, 1280, 72f, false);
                refs.cameraController.EditorCapturePose(GameState.Playing, 1f, 0f, 0.65f);
                SampleClip(refs, refs.runClip, 0.23f);
                tempObjects.Add(InstantiatePreview(cratePrefab, TrackCurve.ToWorld(-LaneWidth, 0f, 8.5f)));
                tempObjects.Add(InstantiatePreview(conePrefab, TrackCurve.ToWorld(LaneWidth, 0f, 9.8f)));
                tempObjects.Add(InstantiatePreview(coinPrefab, TrackCurve.ToWorld(0f, 0.95f, 5.2f)));
                tempObjects.Add(InstantiatePreview(coinPrefab, TrackCurve.ToWorld(0f, 0.95f, 6.9f)));
                tempObjects.Add(InstantiatePreview(coinPrefab, TrackCurve.ToWorld(0f, 0.95f, 8.6f)));
                if (refs.dustEffect != null)
                {
                    ParticleSystem.EmissionModule dustEmission = refs.dustEffect.emission;
                    dustEmission.rateOverTime = 22f; // PlayerController normally sets this each frame; edit mode has no Update
                    refs.dustEffect.Clear();
                    refs.dustEffect.Simulate(0.55f, true, true);
                }
                RenderToPng(refs.cam, rt, width, height, Path.Combine(dir, "02_running.png"));

                // 3) Settings popup over the running scene (BGM on, SFX off -> greyed disabled SFX slider,
                //    jump swipe on, vibration on, nickname + random).
                if (refs.menu != null)
                {
                    refs.menu.EditorCaptureShowSettings();
                }
                RenderToPng(refs.cam, rt, width, height, Path.Combine(dir, "03_settings.png"));

                // 4) Leaderboard (B plan) filled with the confirmed mockup sample data.
                if (refs.menu != null)
                {
                    refs.menu.EditorCaptureShowLeaderboard();
                }
                RenderToPng(refs.cam, rt, width, height, Path.Combine(dir, "04_leaderboard.png"));

                if (refs.menu != null)
                {
                    refs.menu.EditorCaptureHideOverlays();
                }

                // Remove the temp obstacle/coins so the GameOver front close-up of Kiki is unobstructed.
                for (int i = 0; i < tempObjects.Count; i++)
                {
                    if (tempObjects[i] != null)
                    {
                        UnityEngine.Object.DestroyImmediate(tempObjects[i]);
                    }
                }
                tempObjects.Clear();

                // 5) GameOver: camera orbited back to the front showing Kiki's face (@pain) + result card
                //    (score/best inside a card so they never overlap Kiki's belly) + 내 점수 등록 button.
                refs.gameManager.EditorCaptureSetState(GameState.GameOver, 2, 7, 1280, 0f, false);
                refs.cameraController.EditorCapturePose(GameState.GameOver, 0f, 0f, 0f);
                SampleClip(refs, refs.painClip != null ? refs.painClip : refs.idleClip, 0.55f);
                RenderToPng(refs.cam, rt, width, height, Path.Combine(dir, "05_gameover.png"));

                // 6) Help guide card 1/4 (v1.1.2 #8) over the game-over scene.
                if (refs.menu != null)
                {
                    refs.menu.EditorCaptureShowHelp(0);
                }
                RenderToPng(refs.cam, rt, width, height, Path.Combine(dir, "06_help.png"));
                if (refs.menu != null)
                {
                    refs.menu.EditorCaptureHideOverlays();
                }

                // 7) Character select board (v1.1.3): 10 Plumberry characters, Kiki selected.
                if (refs.menu != null)
                {
                    refs.menu.EditorCaptureShowCharacter(0);
                }
                RenderToPng(refs.cam, rt, width, height, Path.Combine(dir, "07_character_select.png"));
                if (refs.menu != null)
                {
                    refs.menu.EditorCaptureHideOverlays();
                }

                if (safeAreaOverridden)
                {
                    SafeAreaFitter.EditorSafeAreaOverride = null;
                    SafeAreaFitter.EditorScreenSizeOverride = null;
                    SafeAreaFitter.ApplyAll();
                }

                refs.cam.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
                rt.Release();
                UnityEngine.Object.DestroyImmediate(rt);
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;

                if (refs.kikiAnimator != null)
                {
                    refs.kikiAnimator.enabled = true;
                }

                // Restore phase 0 + Ready state so the in-memory scene matches the saved scene.
                TrackCurve.DebugPhase = 0f;
                ApplyWorldCurveNow();
                refs.player.transform.position = TrackCurve.ToWorld(0f, 0f, 0f);
                refs.cameraController.EditorCapturePose(GameState.Ready, 0f, 0f, 0f);
                refs.gameManager.EditorCaptureSetState(GameState.Ready, 3, 0, 0, 0f, false);
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[NeonRunnerBuilder] Screenshot capture skipped: " + ex.Message);
            }
        }

        private static void ApplyWorldCurveNow()
        {
            CurvedGridMesh[] meshes = UnityEngine.Object.FindObjectsOfType<CurvedGridMesh>();
            for (int i = 0; i < meshes.Length; i++)
            {
                meshes[i].ApplyNow();
            }
            CurveFollower[] followers = UnityEngine.Object.FindObjectsOfType<CurveFollower>();
            for (int i = 0; i < followers.Length; i++)
            {
                followers[i].ApplyNow();
            }
        }

        private static GameObject InstantiatePreview(GameObject prefab, Vector3 position)
        {
            if (prefab == null)
            {
                return null;
            }
            GameObject go = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            go.transform.position = position;
            return go;
        }

        private static void SampleClip(SceneRefs refs, AnimationClip clip, float time)
        {
            if (clip == null || refs.kikiRoot == null)
            {
                return;
            }
            if (refs.kikiAnimator != null)
            {
                refs.kikiAnimator.enabled = false;
            }
            clip.SampleAnimation(refs.kikiRoot.gameObject, time);
        }

        private static void RenderToPng(Camera cam, RenderTexture rt, int width, int height, string path)
        {
            Canvas.ForceUpdateCanvases();
            cam.Render();
            RenderTexture.active = rt;
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, width, height), 0, 0);
            tex.Apply();

            Color32[] pixels = tex.GetPixels32();
            int maxBrightness = 0;
            int step = 997;
            for (int i = 0; i < pixels.Length; i += step)
            {
                int b = Mathf.Max(pixels[i].r, Mathf.Max(pixels[i].g, pixels[i].b));
                if (b > maxBrightness)
                {
                    maxBrightness = b;
                }
            }

            if (maxBrightness < 10)
            {
                Debug.LogWarning("[NeonRunnerBuilder] Capture '" + Path.GetFileName(path) + "' is black (no graphics device?) — discarded.");
            }
            else
            {
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Debug.Log("[NeonRunnerBuilder] Captured " + Path.GetFileName(path) + " (maxBrightness=" + maxBrightness + ")");
            }

            RenderTexture.active = null;
            UnityEngine.Object.DestroyImmediate(tex);
        }

        // ------------------------------------------------------------------ serialized helpers

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
            {
                return;
            }
            string normalized = path.Replace('\\', '/');
            string parent = Path.GetDirectoryName(normalized).Replace('\\', '/');
            string leaf = Path.GetFileName(normalized);
            if (!AssetDatabase.IsValidFolder(parent))
            {
                EnsureFolder(parent);
            }
            AssetDatabase.CreateFolder(parent, leaf);
        }

        private static void SetObject(SerializedObject so, string propertyName, UnityEngine.Object value)
        {
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop == null)
            {
                Debug.LogWarning("[NeonRunnerBuilder] Serialized property not found: " + propertyName);
                return;
            }
            prop.objectReferenceValue = value;
        }

        private static void SetObjectArray(SerializedObject so, string propertyName, UnityEngine.Object[] values)
        {
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop == null)
            {
                Debug.LogWarning("[NeonRunnerBuilder] Serialized property not found: " + propertyName);
                return;
            }
            prop.arraySize = values != null ? values.Length : 0;
            for (int i = 0; i < prop.arraySize; i++)
            {
                prop.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }
        }

        private static void SetFloat(SerializedObject so, string propertyName, float value)
        {
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop != null)
            {
                prop.floatValue = value;
            }
        }

        private static void SetBool(SerializedObject so, string propertyName, bool value)
        {
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop != null)
            {
                prop.boolValue = value;
            }
        }

        private static void SetString(SerializedObject so, string propertyName, string value)
        {
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop != null)
            {
                prop.stringValue = value;
            }
        }

        private static void SetInt(SerializedObject so, string propertyName, int value)
        {
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop != null)
            {
                prop.intValue = value;
            }
        }

        private static void SetEnum(SerializedObject so, string propertyName, int enumValueIndex)
        {
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop != null)
            {
                prop.enumValueIndex = enumValueIndex;
            }
        }
    }
}
