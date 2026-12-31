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
        private const string ModelsFolder = "Assets/Models/Kiki";

        private const string KikiBasePath = ModelsFolder + "/kiki-the-rabbit.fbx";
        private const string KikiRunPath = ModelsFolder + "/kiki-the-rabbit@run.fbx";
        private const string KikiIdlePath = ModelsFolder + "/kiki-the-rabbit@idle.fbx";
        private const string KikiPainPath = ModelsFolder + "/kiki-the-rabbit@pain.fbx";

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
            public GameObject prefab;
            public AnimatorController controller;
            public Avatar avatar;
            public AnimationClip idleClip;
            public AnimationClip runClip;
            public AnimationClip painClip;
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
            public AnimationClip idleClip;
            public AnimationClip runClip;
            public AnimationClip painClip;
        }

        private sealed class UiRefs
        {
            public Canvas canvas;
            public GameObject hudScores;
            public Text scoreText;
            public Text bestScoreText;
            public Text coinText;
            public Image[] heartIcons;
            public GameObject readyPanel;
            public GameObject gameOverPanel;
            public GameObject pausePanel;
            public Text finalScoreText;
            public Text finalBestText;
            public Button startButton;
            public Button pauseButton;
            public Button resumeButton;
            public Button restartButton;
        }

        // ------------------------------------------------------------------ entry point

        [MenuItem("KikiRunner/Build Android APK")]
        public static void BuildAndroidApk()
        {
            try
            {
                PrepareAndroidSettings();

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

                KikiAssets kiki = ConfigureKikiAssets();
                SceneRefs refs = BuildScene(kiki);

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

        private static void PrepareAndroidSettings()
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
                version = "1.1.0";
            }
            string codeArg = GetEnvOr("APP_VERSION_CODE", GetCommandLineArg("-androidVersionCode"));
            int versionCode;
            if (!int.TryParse(codeArg, out versionCode) || versionCode < 1)
            {
                versionCode = 2;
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
                PlayerSettings.Android.useCustomKeystore = false;
                Debug.LogWarning("[NeonRunnerBuilder] No release keystore provided; falling back to debug signing.");
            }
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

        // ------------------------------------------------------------------ Kiki model (Plumberry Plains Vol. 2)

        private static KikiAssets ConfigureKikiAssets()
        {
            KikiAssets assets = new KikiAssets();
            if (!File.Exists(KikiBasePath))
            {
                Debug.LogWarning("[NeonRunnerBuilder] Kiki model not found at " + KikiBasePath
                    + " — using a procedural placeholder rabbit. Run Tools/fetch_kiki.py to install the real pack.");
                return assets;
            }

            ConfigureKikiImporter(KikiBasePath, false, false);
            ExtractKikiTextures();
            ConfigureKikiImporter(KikiRunPath, true, true);
            ConfigureKikiImporter(KikiIdlePath, true, true);
            ConfigureKikiImporter(KikiPainPath, true, true);

            assets.prefab = AssetDatabase.LoadAssetAtPath<GameObject>(KikiBasePath);
            assets.idleClip = LoadFirstClip(KikiIdlePath);
            assets.runClip = LoadFirstClip(KikiRunPath);
            assets.painClip = LoadFirstClip(KikiPainPath);

            UnityEngine.Object[] baseAssets = AssetDatabase.LoadAllAssetsAtPath(KikiBasePath);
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
                Debug.LogError("[NeonRunnerBuilder] Failed to load Kiki prefab at " + KikiBasePath);
                return assets;
            }

            string controllerPath = AnimationsFolder + "/Kiki.controller";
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
            Debug.Log("[NeonRunnerBuilder] Kiki clips: idle=" + (assets.idleClip != null ? assets.idleClip.name + " (" + assets.idleClip.length.ToString("F2") + "s)" : "null")
                + ", run=" + (assets.runClip != null ? assets.runClip.name + " (" + assets.runClip.length.ToString("F2") + "s)" : "null")
                + ", pain=" + (assets.painClip != null ? assets.painClip.name : "null"));
            return assets;
        }

        private const string KikiTextureFolder = "Assets/Models/Kiki/Textures";
        private static readonly Dictionary<string, Texture2D> KikiTextures = new Dictionary<string, Texture2D>();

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

        /// <summary>Extract the embedded FBX textures (critter_body/head/… PNGs) so Kiki is painted, not plain white.</summary>
        private static void ExtractKikiTextures()
        {
            KikiTextures.Clear();
            EnsureFolder(KikiTextureFolder);
            ModelImporter importer = AssetImporter.GetAtPath(KikiBasePath) as ModelImporter;
            if (importer != null)
            {
                try
                {
                    string abs = Path.GetFullPath(Path.Combine(Application.dataPath, "..", KikiTextureFolder));
                    Directory.CreateDirectory(abs);
                    importer.ExtractTextures(abs);
                }
                catch (Exception ex)
                {
                    Debug.LogWarning("[NeonRunnerBuilder] ExtractTextures failed: " + ex.Message);
                }
            }
            AssetDatabase.Refresh();
            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { KikiTextureFolder });
            for (int i = 0; i < guids.Length; i++)
            {
                string p = AssetDatabase.GUIDToAssetPath(guids[i]);
                Texture2D tex = AssetDatabase.LoadAssetAtPath<Texture2D>(p);
                if (tex != null)
                {
                    KikiTextures[NormalizeTextureKey(tex.name)] = tex;
                }
            }
            UnityEngine.Object[] subs = AssetDatabase.LoadAllAssetsAtPath(KikiBasePath);
            for (int i = 0; i < subs.Length; i++)
            {
                Texture2D tex = subs[i] as Texture2D;
                if (tex != null)
                {
                    string key = NormalizeTextureKey(tex.name);
                    if (!KikiTextures.ContainsKey(key))
                    {
                        KikiTextures[key] = tex;
                    }
                }
            }
            Debug.Log("[NeonRunnerBuilder] Kiki textures: " + string.Join(", ", KikiTextures.Keys));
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

        private static Material ConvertKikiMaterial(Material source)
        {
            if (source == null)
            {
                return null;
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
                if (KikiTextures.TryGetValue(key, out found))
                {
                    texture = found;
                }
                else
                {
                    foreach (KeyValuePair<string, Texture2D> pair in KikiTextures)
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
            string path = MaterialsFolder + "/Kiki_" + safeName + ".mat";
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
            Debug.Log("[NeonRunnerBuilder] Kiki material " + safeName + " texture=" + (texture != null ? texture.name : "null"));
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

        private static SceneRefs BuildScene(KikiAssets kiki)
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

            Material matSky = CreateUnlit("SkyGradient", Color.white, skyTex);
            // UVs on the curved road/curb meshes already encode metres/tile, so tiling stays (1,1).
            Material matRoad = CreateLit("Road", Color.white, roadTex, Vector2.one, 0.15f, 0f, 0f);
            Material matCurb = CreateLit("Curb", Color.white, curbTex, Vector2.one, 0.15f, 0f, 0f);
            Material matCrate = CreateLit("Crate", Color.white, crateTex, Vector2.one, 0.12f, 0f, 0f);
            Material matBarricade = CreateLit("Barricade", Color.white, barricadeTex, Vector2.one, 0.12f, 0f, 0f);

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

            AddSphere(null, "Sun", new Vector3(-50f, 54f, 188f), new Vector3(15f, 15f, 15f), matSun);

            // Front rainbow (visible while running) + a smaller back rainbow for the title front view.
            CreateRainbow("RainbowFront", 192f, -12f, 47f, 1.35f);
            CreateRainbow("RainbowBack", -96f, 0f, 27f, 1.0f);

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
            CreateCastle(matCastleWall, matCastleRoof, matGate);
            CreateWindmill(new Vector3(-12.5f, 0f, 42f), matWindmillWall, matRoofPink, matFence, matCloud);

            float[] treeZ = new float[] { 14f, 22.5f, 31f, 39.5f, 48f, 56.5f, 65f, 73.5f };
            for (int i = 0; i < treeZ.Length; i++)
            {
                CreateBlossomTree(-6.9f, treeZ[i], 1.35f + (i % 2) * 0.12f, matTrunk, matBlossomA, matBlossomB);
                CreateBlossomTree(6.9f, treeZ[i] + 4.1f, 1.3f + ((i + 1) % 2) * 0.14f, matTrunk, matBlossomA, matBlossomB);
            }
            float[] farTreeZ = new float[] { 18f, 34f, 50f, 66f };
            for (int i = 0; i < farTreeZ.Length; i++)
            {
                CreateBlossomTree(-10.6f, farTreeZ[i], 1.6f, matTrunk, matBlossomB, matBlossomA);
                CreateBlossomTree(10.6f, farTreeZ[i] + 5f, 1.6f, matTrunk, matBlossomB, matBlossomA);
            }
            // Title backdrop trees behind Kiki (-Z), seen from the front camera.
            CreateBlossomTree(-6.9f, -7f, 1.45f, matTrunk, matBlossomA, matBlossomB);
            CreateBlossomTree(6.9f, -10f, 1.4f, matTrunk, matBlossomA, matBlossomB);
            CreateBlossomTree(-10.4f, -16f, 1.65f, matTrunk, matBlossomB, matBlossomA);
            CreateBlossomTree(10.4f, -20f, 1.6f, matTrunk, matBlossomB, matBlossomA);

            CreateFence(-4.95f, 7f, 60f, matFence);
            CreateFence(4.95f, 7f, 60f, matFence);
            CreateFence(-4.95f, -21f, -4f, matFence);
            CreateFence(4.95f, -21f, -4f, matFence);

            Material[] flowerMats = new Material[] { matFlowerPink, matFlowerYellow, matFlowerWhite, matFlowerPurple };
            for (int i = 0; i < 16; i++)
            {
                float z = 9f + i * 3.3f;
                CreateFlower(-5.35f - (i % 3) * 0.35f, z, flowerMats[i % flowerMats.Length], matStem, matFlowerYellow);
                CreateFlower(5.35f + ((i + 1) % 3) * 0.35f, z + 1.4f, flowerMats[(i + 2) % flowerMats.Length], matStem, matFlowerYellow);
            }
            for (int i = 0; i < 8; i++)
            {
                float z = -19f + i * 2.6f;
                CreateFlower(-5.35f, z, flowerMats[i % flowerMats.Length], matStem, matFlowerYellow);
                CreateFlower(5.35f, z + 1.2f, flowerMats[(i + 1) % flowerMats.Length], matStem, matFlowerYellow);
            }

            // Near-road bushes rushing past for speed cues (seq 618).
            for (int i = 0; i < 12; i++)
            {
                float z = 6f + i * 4.7f;
                CreateBush(-6.25f - (i % 2) * 0.35f, z, 1.0f + (i % 3) * 0.12f, matHillA, matHillB);
                CreateBush(6.25f + ((i + 1) % 2) * 0.35f, z + 2.1f, 1.0f + ((i + 1) % 3) * 0.1f, matHillB, matHillA);
            }
            for (int i = 0; i < 5; i++)
            {
                CreateBush(-6.2f, -18f + i * 3f, 0.95f, matHillA, matHillB);
                CreateBush(6.2f, -16.5f + i * 3f, 0.95f, matHillB, matHillA);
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

            // ---- player (Kiki)
            GameObject playerGo = new GameObject("Player");
            playerGo.transform.position = Vector3.zero;

            Transform pivot = new GameObject("KikiPivot").transform;
            pivot.SetParent(playerGo.transform, false);

            Animator animator = null;
            Transform kikiRoot = pivot;
            if (kiki.prefab != null)
            {
                GameObject kikiModel = (GameObject)PrefabUtility.InstantiatePrefab(kiki.prefab, pivot);
                kikiModel.name = "KikiModel";
                kikiModel.transform.localPosition = Vector3.zero;
                // The pack's model already faces +Z (front +Z): the title/game-over front camera at +Z sees her face,
                // and the chase camera behind (-Z) sees her back with the mint backpack. Keep the imported upright rotation.
                Quaternion importedRotation = kikiModel.transform.localRotation;
                kikiModel.transform.localRotation = importedRotation;
                kikiModel.transform.localScale = Vector3.one;

                // Fit to target height and sit feet on the road.
                // NOTE: the FBX's root node carries the pack's cm/100 scale, which we overwrite here, so the
                // imported prefab can be millimetres tall (~0.005 m). Never clamp the measured height upward.
                Bounds bounds = CalculateBounds(kikiModel);
                Debug.Log("[NeonRunnerBuilder] Kiki raw bounds=" + bounds.size.ToString("F4") + " center=" + bounds.center.ToString("F3"));
                float scale = KikiTargetHeight / Mathf.Max(0.00001f, bounds.size.y);
                if (float.IsNaN(scale) || float.IsInfinity(scale) || scale <= 0f || scale > 100000f)
                {
                    scale = 1f;
                }
                kikiModel.transform.localScale = Vector3.one * scale;
                bounds = CalculateBounds(kikiModel);
                kikiModel.transform.position += new Vector3(-bounds.center.x, -bounds.min.y, -bounds.center.z);

                EnsureKikiMaterials(kikiModel);
                AttachBackpack(kikiModel);

                Debug.Log("[NeonRunnerBuilder] Kiki fit: bounds=" + bounds.size.ToString("F2") + " scale=" + scale.ToString("F3")
                    + " rootPos=" + kikiModel.transform.position.ToString("F2") + " renderers=" + kikiModel.GetComponentsInChildren<Renderer>(true).Length);

                animator = kikiModel.GetComponent<Animator>();
                if (animator == null)
                {
                    animator = kikiModel.AddComponent<Animator>();
                }
                animator.runtimeAnimatorController = kiki.controller;
                animator.avatar = kiki.avatar;
                animator.applyRootMotion = false;
                animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
                kikiRoot = kikiModel.transform;
            }
            else
            {
                BuildPlaceholderRabbit(pivot);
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
            playerSo.ApplyModifiedPropertiesWithoutUndo();

            // ---- obstacle & coin prefabs + spawner
            GameObject cratePrefab = CreateCratePrefab(matCrate);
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
            sfxSo.ApplyModifiedPropertiesWithoutUndo();

            GameManager gameManager = gameManagerGo.AddComponent<GameManager>();
            UiRefs ui = BuildUi(gameManager);

            SerializedObject gmSo = new SerializedObject(gameManager);
            SetObject(gmSo, "cameraController", cameraController);
            SetObject(gmSo, "playerController", player);
            SetObject(gmSo, "obstacleSpawner", spawner);
            SetObject(gmSo, "soundFx", soundFx);
            SetObject(gmSo, "coinSparkleFx", coinSparkle);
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
            refs.idleClip = kiki.idleClip;
            refs.runClip = kiki.runClip;
            refs.painClip = kiki.painClip;
            return refs;
        }

        // ------------------------------------------------------------------ environment builders

        private static void CreateRainbow(string namePrefix, float z, float centerX, float baseRadius, float thickness)
        {
            Color32[] colors = new Color32[]
            {
                new Color32(255, 117, 134, 255), new Color32(255, 172, 112, 255), new Color32(255, 226, 110, 255),
                new Color32(152, 233, 162, 255), new Color32(126, 200, 255, 255), new Color32(196, 160, 255, 255)
            };
            for (int i = 0; i < colors.Length; i++)
            {
                float radius = baseRadius - i * 1.15f;
                GameObject arcGo = new GameObject(namePrefix + "Arc" + i);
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
                line.useWorldSpace = true;
                line.shadowCastingMode = ShadowCastingMode.Off;
                line.receiveShadows = false;
                line.sharedMaterial = CreateUnlit(namePrefix + "_" + i, colors[i]);
            }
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

        private static void AddCurveFollower(GameObject root, Vector3 logicalPosition, bool followCurveYaw = false)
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
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void CreateBlossomTree(float x, float z, float scale, Material trunk, Material pinkA, Material pinkB)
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
            AddCurveFollower(root, logical);
        }

        private static void CreateFence(float x, float zStart, float zEnd, Material white)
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
                AddCurveFollower(seg, logical);
            }
        }

        private static void CreateFlower(float x, float z, Material petal, Material stem, Material center)
        {
            GameObject root = new GameObject("Flower");
            Vector3 logical = new Vector3(x, 0f, z);
            root.transform.position = logical;
            AddCylinder(root.transform, "Stem", new Vector3(0f, 0.22f, 0f), new Vector3(0.06f, 0.22f, 0.06f), stem, false);
            AddSphere(root.transform, "Petal", new Vector3(0f, 0.5f, 0f), new Vector3(0.32f, 0.26f, 0.32f), petal, false);
            AddSphere(root.transform, "Center", new Vector3(0f, 0.56f, 0f), new Vector3(0.13f, 0.11f, 0.13f), center, false);
            AddCurveFollower(root, logical);
        }

        private static void CreateBush(float x, float z, float scale, Material greenA, Material greenB)
        {
            GameObject root = new GameObject("Bush");
            Vector3 logical = new Vector3(x, 0f, z);
            root.transform.position = logical;
            root.transform.localScale = Vector3.one * scale;
            AddSphere(root.transform, "Body", new Vector3(0f, 0.34f, 0f), new Vector3(1.05f, 0.72f, 0.95f), greenA, false);
            AddSphere(root.transform, "Top", new Vector3(0.24f, 0.56f, 0.1f), new Vector3(0.66f, 0.52f, 0.62f), greenB, false);
            AddCurveFollower(root, logical);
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
            AddCurveFollower(root, position, true);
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
            AddCurveFollower(root, logical, true);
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

        private static void AttachRoadScroller(GameObject target, float metresPerTile)
        {
            RoadScroller scroller = target.AddComponent<RoadScroller>();
            SerializedObject so = new SerializedObject(scroller);
            SetFloat(so, "worldLengthPerTile", metresPerTile);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        // ------------------------------------------------------------------ Kiki materials & accessories

        private static void EnsureKikiMaterials(GameObject kikiModel)
        {
            Renderer[] renderers = kikiModel.GetComponentsInChildren<Renderer>(true);
            for (int r = 0; r < renderers.Length; r++)
            {
                Material[] materials = renderers[r].sharedMaterials;
                MeshFilter meshFilter = renderers[r].GetComponent<MeshFilter>();
                SkinnedMeshRenderer skinned = renderers[r] as SkinnedMeshRenderer;
                int verts = meshFilter != null && meshFilter.sharedMesh != null ? meshFilter.sharedMesh.vertexCount
                    : (skinned != null && skinned.sharedMesh != null ? skinned.sharedMesh.vertexCount : -1);
                Debug.Log("[NeonRunnerBuilder] Kiki renderer " + renderers[r].name + " type=" + renderers[r].GetType().Name
                    + " enabled=" + renderers[r].enabled + " bounds=" + renderers[r].bounds.size.ToString("F2")
                    + " localScale=" + renderers[r].transform.lossyScale.ToString("F2") + " verts=" + verts + " mats=" + materials.Length);
                for (int m = 0; m < materials.Length; m++)
                {
                    if (materials[m] != null)
                    {
                        Debug.Log("[NeonRunnerBuilder]   mat " + materials[m].name + " shader=" + (materials[m].shader != null ? materials[m].shader.name : "null"));
                    }
                    materials[m] = ConvertKikiMaterial(materials[m]);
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

        private static void BuildPlaceholderRabbit(Transform pivot)
        {
            Material white = CreateLit("PlaceholderWhite", new Color32(255, 252, 248, 255));
            Material pink = CreateLit("PlaceholderPink", RibbonPink);
            GameObject root = new GameObject("PlaceholderRabbit");
            root.transform.SetParent(pivot, false);
            AddSphere(root.transform, "Body", new Vector3(0f, 0.55f, 0f), new Vector3(0.75f, 0.95f, 0.65f), white, false);
            AddSphere(root.transform, "Head", new Vector3(0f, 1.25f, 0f), new Vector3(0.8f, 0.72f, 0.75f), white, false);
            AddSphere(root.transform, "EarL", new Vector3(-0.22f, 1.85f, 0f), new Vector3(0.18f, 0.7f, 0.18f), white, false);
            AddSphere(root.transform, "EarR", new Vector3(0.22f, 1.85f, 0f), new Vector3(0.18f, 0.7f, 0.18f), white, false);
            AddSphere(root.transform, "Tail", new Vector3(0f, 0.5f, -0.35f), new Vector3(0.25f, 0.25f, 0.25f), white, false);
            AddSphere(root.transform, "Nose", new Vector3(0f, 1.22f, 0.38f), new Vector3(0.1f, 0.08f, 0.08f), pink, false);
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

        private static GameObject CreateCratePrefab(Material crateMat)
        {
            GameObject root = new GameObject("ObstacleCrate");
            ObstacleMover mover = root.AddComponent<ObstacleMover>();
            SerializedObject so = new SerializedObject(mover);
            SetFloat(so, "halfWidth", 0.56f);
            SetFloat(so, "halfDepth", 0.46f);
            so.ApplyModifiedPropertiesWithoutUndo();

            AddBox(root.transform, "Visual", new Vector3(0f, 0.56f, 0f), new Vector3(1.12f, 1.12f, 1.0f), crateMat, false);
            return SavePrefab(root, PrefabsFolder + "/ObstacleCrate.prefab");
        }

        private static GameObject CreateConePrefab(Material blue, Material blueDark, Material white)
        {
            GameObject root = new GameObject("ObstacleCone");
            ObstacleMover mover = root.AddComponent<ObstacleMover>();
            SerializedObject so = new SerializedObject(mover);
            SetFloat(so, "halfWidth", 0.42f);
            SetFloat(so, "halfDepth", 0.42f);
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

        private static UiRefs BuildUi(GameManager gameManager)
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

            Color white = new Color(1f, 1f, 1f, 1f);

            // --- HUD root (always visible) ---
            RectTransform hud = CreateUiRect("HUD", canvasGo.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);

            // Top-left: coin icon + count
            RectTransform coinIconRt = CreateUiRect("CoinIcon", hud, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(34f, -34f), new Vector2(82f, 82f));
            Image coinIcon = coinIconRt.gameObject.AddComponent<Image>();
            coinIcon.sprite = coinSprite;
            coinIcon.preserveAspect = true;
            coinIcon.raycastTarget = false;

            RectTransform coinTextRt = CreateUiRect("CoinText", hud, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(126f, -42f), new Vector2(260f, 70f));
            ui.coinText = CreateText(coinTextRt, "0", font, 68, TextAnchor.MiddleLeft, white, true, true);

            // Hearts x3 underneath coin count
            ui.heartIcons = new Image[3];
            for (int i = 0; i < 3; i++)
            {
                RectTransform heartRt = CreateUiRect("Heart" + i, hud, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(34f + i * 76f, -126f), new Vector2(68f, 68f));
                Image heart = heartRt.gameObject.AddComponent<Image>();
                heart.sprite = heartSprite;
                heart.preserveAspect = true;
                heart.raycastTarget = false;
                heart.color = white;
                ui.heartIcons[i] = heart;
            }

            // Top-center: "점수" label + huge score number + best ribbon (hidden on GameOver to keep Kiki's face clear)
            RectTransform hudScores = CreateUiRect("HUDScores", hud, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            ui.hudScores = hudScores.gameObject;
            RectTransform scoreLabelRt = CreateUiRect("ScoreLabel", hudScores, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -18f), new Vector2(360f, 64f));
            CreateText(scoreLabelRt, "점수", font, 58, TextAnchor.MiddleCenter, white, true, true);

            RectTransform scoreRt = CreateUiRect("ScoreText", hudScores, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -78f), new Vector2(1040f, 300f));
            ui.scoreText = CreateText(scoreRt, "0", font, 300, TextAnchor.MiddleCenter, white, true, true);
            ui.scoreText.resizeTextForBestFit = true;
            ui.scoreText.resizeTextMinSize = 120;
            ui.scoreText.resizeTextMaxSize = 300;
            Outline scoreOutline = scoreRt.gameObject.AddComponent<Outline>();
            scoreOutline.effectColor = new Color(0.95f, 0.42f, 0.62f, 0.85f);
            scoreOutline.effectDistance = new Vector2(4f, -4f);

            RectTransform ribbonRt = CreateUiRect("BestRibbon", hudScores, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -392f), new Vector2(420f, 84f));
            Image ribbon = ribbonRt.gameObject.AddComponent<Image>();
            ribbon.sprite = ribbonSprite;
            ribbon.type = Image.Type.Sliced;
            ribbon.raycastTarget = false;
            RectTransform bestTextRt = CreateUiRect("BestScoreText", ribbonRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            ui.bestScoreText = CreateText(bestTextRt, "최고 0", font, 50, TextAnchor.MiddleCenter, white, true, true);

            // Top-right: pause button
            RectTransform pauseRt = CreateUiRect("PauseButton", hud, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-34f, -34f), new Vector2(116f, 116f));
            Image pauseImage = pauseRt.gameObject.AddComponent<Image>();
            pauseImage.sprite = circleSprite;
            pauseImage.preserveAspect = true;
            Button pauseButton = pauseRt.gameObject.AddComponent<Button>();
            pauseButton.targetGraphic = pauseImage;
            ConfigureButtonColors(pauseButton);
            UnityEventTools.AddPersistentListener(pauseButton.onClick, new UnityEngine.Events.UnityAction(gameManager.OnPausePressed));
            ui.pauseButton = pauseButton;
            RectTransform bar1 = CreateUiRect("Bar1", pauseRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-15f, 0f), new Vector2(15f, 48f));
            CreateSolidImage(bar1, new Color32(255, 143, 184, 255));
            RectTransform bar2 = CreateUiRect("Bar2", pauseRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(15f, 0f), new Vector2(15f, 48f));
            CreateSolidImage(bar2, new Color32(255, 143, 184, 255));

            // --- ReadyPanel (bottom big start button) ---
            RectTransform readyRt = CreateUiRect("ReadyPanel", canvasGo.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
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

            // --- PausePanel ---
            RectTransform pausePanelRt = CreateUiRect("PausePanel", canvasGo.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            ui.pausePanel = pausePanelRt.gameObject;
            Image pauseDim = pausePanelRt.gameObject.AddComponent<Image>();
            pauseDim.color = new Color(0.20f, 0.13f, 0.28f, 0.62f);

            RectTransform pauseTitleRt = CreateUiRect("PauseTitle", pausePanelRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 180f), new Vector2(800f, 180f));
            Text pauseTitle = CreateText(pauseTitleRt, "일시정지", font, 132, TextAnchor.MiddleCenter, white, true, true);
            pauseTitle.gameObject.AddComponent<Outline>().effectColor = new Color(0.95f, 0.42f, 0.62f, 0.9f);

            RectTransform resumeRt = CreateUiRect("ResumeButton", pausePanelRt, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -130f), new Vector2(620f, 176f));
            Button resumeButton = CreateSpriteButton(resumeRt, buttonSprite, true, new UnityEngine.Events.UnityAction(gameManager.OnResumePressed));
            ui.resumeButton = resumeButton;
            RectTransform resumeLabelRt = CreateUiRect("Label", resumeRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(resumeLabelRt, "계속하기", font, 78, TextAnchor.MiddleCenter, white, true, true);

            // --- GameOverPanel: light dim + bottom info so Kiki's face stays visible in the front camera (seq 617)
            RectTransform overRt = CreateUiRect("GameOverPanel", canvasGo.transform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            ui.gameOverPanel = overRt.gameObject;
            Image overDim = overRt.gameObject.AddComponent<Image>();
            overDim.color = new Color(0.20f, 0.13f, 0.28f, 0.20f);

            RectTransform overTitleRt = CreateUiRect("Title", overRt, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -150f), new Vector2(900f, 190f));
            Text overTitle = CreateText(overTitleRt, "게임 오버", font, 132, TextAnchor.MiddleCenter, white, true, true);
            overTitle.gameObject.AddComponent<Outline>().effectColor = new Color(0.95f, 0.42f, 0.62f, 0.9f);

            RectTransform finalScoreRt = CreateUiRect("FinalScoreText", overRt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 600f), new Vector2(900f, 130f));
            ui.finalScoreText = CreateText(finalScoreRt, "점수 0", font, 92, TextAnchor.MiddleCenter, white, true, true);

            RectTransform finalBestRt = CreateUiRect("FinalBestText", overRt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 505f), new Vector2(900f, 96f));
            ui.finalBestText = CreateText(finalBestRt, "최고 0", font, 62, TextAnchor.MiddleCenter, new Color(1f, 0.88f, 0.94f, 1f), true, true);

            RectTransform restartRt = CreateUiRect("RestartButton", overRt, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(640f, 184f));
            Button restartButton = CreateSpriteButton(restartRt, buttonSprite, true, new UnityEngine.Events.UnityAction(gameManager.OnRestartPressed));
            ui.restartButton = restartButton;
            RectTransform restartLabelRt = CreateUiRect("Label", restartRt, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
            CreateText(restartLabelRt, "다시 시작", font, 80, TextAnchor.MiddleCenter, white, true, true);

            // Initial visibility: Ready
            ui.readyPanel.SetActive(true);
            ui.pausePanel.SetActive(false);
            ui.gameOverPanel.SetActive(false);
            ui.pauseButton.gameObject.SetActive(false);

            return ui;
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
                refs.gameManager.EditorCaptureSetState(GameState.Ready, 3, 0, 0);
                refs.cameraController.EditorCapturePose(GameState.Ready, 0f, 0f, 0f);
                SampleClip(refs, refs.idleClip, 0.8f);
                RenderToPng(refs.cam, rt, width, height, Path.Combine(dir, "01_title_front_camera.png"));

                // 2) Running: chase camera behind Kiki on the curved road + downhill + dust + perspective.
                TrackCurve.DebugPhase = capturePhase;
                ApplyWorldCurveNow();
                refs.player.transform.position = TrackCurve.ToWorld(0f, 0f, 0f);
                refs.gameManager.EditorCaptureSetState(GameState.Playing, 3, 7, 1280);
                refs.cameraController.EditorCapturePose(GameState.Playing, 1f, 0f, 0.65f);
                SampleClip(refs, refs.runClip, 0.23f);
                if (refs.kikiRoot != null)
                {
                    Renderer[] kikiRenderers = refs.kikiRoot.GetComponentsInChildren<Renderer>(true);
                    for (int r = 0; r < kikiRenderers.Length; r++)
                    {
                        Debug.Log("[NeonRunnerBuilder] Capture Kiki renderer " + kikiRenderers[r].name + " active=" + kikiRenderers[r].gameObject.activeInHierarchy
                            + " enabled=" + kikiRenderers[r].enabled + " pos=" + kikiRenderers[r].bounds.center.ToString("F2")
                            + " size=" + kikiRenderers[r].bounds.size.ToString("F2"));
                    }
                }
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
                RenderToPng(refs.cam, rt, width, height, Path.Combine(dir, "02_running_rear_curved_road.png"));

                // 3) Collision moment: rear camera, 2 hearts, crash FX, pain pose, obstacle right in front.
                refs.gameManager.EditorCaptureSetState(GameState.Playing, 2, 7, 1280);
                refs.cameraController.EditorCapturePose(GameState.Playing, 1f, 0f, 0.65f);
                SampleClip(refs, refs.painClip != null ? refs.painClip : refs.runClip, 0.35f);
                if (tempObjects.Count > 0 && tempObjects[0] != null)
                {
                    tempObjects[0].transform.position = TrackCurve.ToWorld(0f, 0f, 2.2f);
                }
                if (tempObjects.Count > 1 && tempObjects[1] != null)
                {
                    tempObjects[1].transform.position = TrackCurve.ToWorld(LaneWidth, 0f, 8.5f);
                }
                if (refs.crashEffect != null)
                {
                    refs.crashEffect.transform.position = TrackCurve.ToWorld(0f, 0.9f, 0.4f);
                    refs.crashEffect.Simulate(0.10f, true, true);
                }
                RenderToPng(refs.cam, rt, width, height, Path.Combine(dir, "03_collision.png"));

                // Remove the temp obstacle/coins so the GameOver front close-up of Kiki is unobstructed.
                for (int i = 0; i < tempObjects.Count; i++)
                {
                    if (tempObjects[i] != null)
                    {
                        UnityEngine.Object.DestroyImmediate(tempObjects[i]);
                    }
                }
                tempObjects.Clear();

                // 4) GameOver: camera orbited back to the front showing Kiki's face (@pain) + GameOver UI.
                refs.gameManager.EditorCaptureSetState(GameState.GameOver, 2, 7, 1280);
                refs.cameraController.EditorCapturePose(GameState.GameOver, 0f, 0f, 0f);
                SampleClip(refs, refs.painClip != null ? refs.painClip : refs.idleClip, 0.55f);
                RenderToPng(refs.cam, rt, width, height, Path.Combine(dir, "04_gameover_front_camera.png"));

                for (int i = 0; i < tempObjects.Count; i++)
                {
                    if (tempObjects[i] != null)
                    {
                        UnityEngine.Object.DestroyImmediate(tempObjects[i]);
                    }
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
                refs.gameManager.EditorCaptureSetState(GameState.Ready, 3, 0, 0);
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
