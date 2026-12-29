using System;
using System.IO;
using TMPro;
using UnityEditor;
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

namespace NeonRunner.Editor
{
    /// <summary>
    /// Neon Runner: URP 3D 씬/프리팹/머티리얼/UI를 코드로 새로 만들고 Android APK를 빌드한다.
    /// </summary>
    public static class NeonRunnerBuilder
    {
        private const string ScenePath = "Assets/Scenes/Main.unity";
        private const string PrefabPath = "Assets/Prefabs/Obstacle.prefab";
        private const string ScenesFolder = "Assets/Scenes";
        private const string PrefabsFolder = "Assets/Prefabs";
        private const string MaterialsFolder = "Assets/Materials";
        private const string TexturesFolder = "Assets/Textures";
        private const string SettingsFolder = "Assets/Settings";

        private static readonly Color PlayerColor = new Color32(0x00, 0xE5, 0xFF, 0xFF);
        private static readonly Color ObstacleColor = new Color32(0xFF, 0x1E, 0x6E, 0xFF);
        private static readonly Color RoadColor = new Color32(0x0A, 0x0F, 0x24, 0xFF);
        private static readonly Color FogColor = new Color32(0x07, 0x0B, 0x1C, 0xFF);
        private static readonly Color BackgroundColor = new Color32(0x05, 0x07, 0x12, 0xFF);

        [MenuItem("NeonRunner/Build Android APK")]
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

                EnsureUrpPipeline();

                Material playerMat = CreateEmissiveMaterial(MaterialsFolder + "/Player.mat", PlayerColor, 2.5f);
                Material obstacleMat = CreateEmissiveMaterial(MaterialsFolder + "/Obstacle.mat", ObstacleColor, 3.0f);
                Material roadMat = CreateRoadMaterial();
                Material particleMat = CreateParticleMaterial(MaterialsFolder + "/CrashFX.mat", PlayerColor);
                TMP_FontAsset font = LoadDefaultFont();

                Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                BuildScene(playerMat, obstacleMat, roadMat, particleMat, font);

                if (!EditorSceneManager.SaveScene(scene, ScenePath))
                {
                    Debug.LogError("[NeonRunnerBuilder] Failed to save scene: " + ScenePath);
                    EditorApplication.Exit(1);
                    return;
                }

                AssetDatabase.SaveAssets();
                AssetDatabase.Refresh();

                EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };

                BuildApk();
            }
            catch (Exception ex)
            {
                Debug.LogError("[NeonRunnerBuilder] Build failed with exception: " + ex);
                EditorApplication.Exit(1);
            }
        }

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
            PlayerSettings.productName = "Neon Runner";
            PlayerSettings.bundleVersion = "0.1.0";
            PlayerSettings.Android.bundleVersionCode = 1;
        }

        private static void EnsureUrpPipeline()
        {
            string rendererPath = SettingsFolder + "/NeonRunner_Renderer.asset";
            string pipelinePath = SettingsFolder + "/NeonRunner_URP.asset";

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
            AssetDatabase.SaveAssets();
        }

        private static Material CreateEmissiveMaterial(string assetPath, Color baseColor, float emissionIntensity)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                shader = AssetDatabase.LoadAssetAtPath<Shader>("Packages/com.unity.render-pipelines.universal/Shaders/Lit.shader");
            }
            if (shader == null)
            {
                Debug.LogWarning("[NeonRunnerBuilder] URP/Lit shader not found for " + assetPath);
                return null;
            }

            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else
            {
                mat.shader = shader;
            }

            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Smoothness", 0.55f);
            mat.SetFloat("_Metallic", 0.1f);
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", baseColor * emissionIntensity);
            mat.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Material CreateRoadMaterial()
        {
            string assetPath = MaterialsFolder + "/Road.mat";
            Texture2D gridTexture = CreateRoadGridTexture(TexturesFolder + "/RoadGrid.png");
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                shader = AssetDatabase.LoadAssetAtPath<Shader>("Packages/com.unity.render-pipelines.universal/Shaders/Lit.shader");
            }
            if (shader == null)
            {
                Debug.LogWarning("[NeonRunnerBuilder] URP/Lit shader not found for road material");
                return null;
            }

            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else
            {
                mat.shader = shader;
            }

            mat.SetColor("_BaseColor", RoadColor);
            mat.SetFloat("_Smoothness", 0.35f);
            mat.SetFloat("_Metallic", 0.0f);
            if (gridTexture != null)
            {
                mat.SetTexture("_BaseMap", gridTexture);
                mat.SetTextureScale("_BaseMap", new Vector2(1f, 8f));
            }
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static Texture2D CreateRoadGridTexture(string assetPath)
        {
            const int size = 64;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            Color line = new Color(0.10f, 0.24f, 0.50f, 1f);
            Color fill = new Color(0.039f, 0.059f, 0.141f, 1f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool isLine = x == 0 || y == 0 || x == size / 2 || y == size / 2;
                    texture.SetPixel(x, y, isLine ? line : fill);
                }
            }
            texture.Apply();

            File.WriteAllBytes(assetPath, texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

            TextureImporter importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
            if (importer != null)
            {
                importer.wrapMode = TextureWrapMode.Repeat;
                importer.filterMode = FilterMode.Bilinear;
                importer.mipmapEnabled = true;
                importer.SaveAndReimport();
            }

            return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
        }

        private static Material CreateParticleMaterial(string assetPath, Color color)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader == null)
            {
                return null;
            }
            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else
            {
                mat.shader = shader;
            }
            mat.SetColor("_BaseColor", color);
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static TMP_FontAsset LoadDefaultFont()
        {
            TMP_FontAsset font = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(
                "Assets/TextMesh Pro/Resources/Fonts & Materials/LiberationSans SDF.asset");
            if (font == null)
            {
                Debug.LogWarning("[NeonRunnerBuilder] LiberationSans SDF font asset not found; TMP will fall back to its own default.");
            }
            return font;
        }

        private static void BuildScene(Material playerMat, Material obstacleMat, Material roadMat, Material particleMat, TMP_FontAsset font)
        {
            RenderSettings.fog = true;
            RenderSettings.fogMode = FogMode.ExponentialSquared;
            RenderSettings.fogColor = FogColor;
            RenderSettings.fogDensity = 0.028f;
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.05f, 0.07f, 0.15f, 1f);
            RenderSettings.skybox = null;

            // Directional light
            GameObject lightGo = new GameObject("Directional Light");
            Light directional = lightGo.AddComponent<Light>();
            directional.type = LightType.Directional;
            directional.color = new Color(0.55f, 0.70f, 1.0f, 1f);
            directional.intensity = 1.1f;
            directional.shadows = LightShadows.None;
            lightGo.transform.rotation = Quaternion.Euler(55f, -35f, 0f);

            // Global Volume (Bloom / ColorAdjustments / Vignette, null-safe)
            CreateGlobalVolume();

            // Road
            GameObject roadGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            roadGo.name = "Road";
            roadGo.transform.position = new Vector3(0f, -0.5f, 80f);
            roadGo.transform.localScale = new Vector3(10f, 1f, 220f);
            Collider roadCollider = roadGo.GetComponent<Collider>();
            if (roadCollider != null)
            {
                UnityEngine.Object.DestroyImmediate(roadCollider);
            }
            MeshRenderer roadRenderer = roadGo.GetComponent<MeshRenderer>();
            if (roadRenderer != null && roadMat != null)
            {
                roadRenderer.sharedMaterial = roadMat;
            }
            roadGo.AddComponent<RoadScroller>();

            // Player
            GameObject playerGo = new GameObject("Player");
            playerGo.tag = "Player";
            playerGo.transform.position = new Vector3(0f, 0.75f, 0f);

            BoxCollider playerCollider = playerGo.AddComponent<BoxCollider>();
            playerCollider.center = Vector3.zero;
            playerCollider.size = new Vector3(0.9f, 0.8f, 1.1f);
            playerCollider.isTrigger = false;

            Rigidbody playerBody = playerGo.AddComponent<Rigidbody>();
            playerBody.useGravity = false;
            playerBody.isKinematic = true;

            PlayerController playerController = playerGo.AddComponent<PlayerController>();

            GameObject visualGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visualGo.name = "Visual";
            Collider visualCollider = visualGo.GetComponent<Collider>();
            if (visualCollider != null)
            {
                UnityEngine.Object.DestroyImmediate(visualCollider);
            }
            visualGo.transform.SetParent(playerGo.transform, false);
            visualGo.transform.localPosition = Vector3.zero;
            visualGo.transform.localScale = new Vector3(0.9f, 0.7f, 1.3f);
            MeshRenderer visualRenderer = visualGo.GetComponent<MeshRenderer>();
            if (visualRenderer != null && playerMat != null)
            {
                visualRenderer.sharedMaterial = playerMat;
            }

            ParticleSystem crashFx = CreateCrashFx(playerGo.transform, particleMat);

            SerializedObject playerSo = new SerializedObject(playerController);
            SetObject(playerSo, "visualModel", visualGo.transform);
            SetObject(playerSo, "crashEffect", crashFx);
            SetString(playerSo, "obstacleTag", "Obstacle");
            playerSo.ApplyModifiedPropertiesWithoutUndo();

            // Camera
            GameObject cameraGo = new GameObject("Main Camera");
            cameraGo.tag = "MainCamera";
            cameraGo.transform.position = new Vector3(0f, 5.5f, -9.5f);
            cameraGo.transform.rotation = Quaternion.Euler(20f, 0f, 0f);

            Camera cam = cameraGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = BackgroundColor;
            cam.fieldOfView = 60f;
            cam.nearClipPlane = 0.1f;
            cam.farClipPlane = 260f;
            cam.allowHDR = true;
            cam.allowMSAA = true;

            UniversalAdditionalCameraData camData = cameraGo.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;

            CameraController cameraController = cameraGo.AddComponent<CameraController>();
            SerializedObject cameraSo = new SerializedObject(cameraController);
            SetObject(cameraSo, "target", playerGo.transform);
            cameraSo.ApplyModifiedPropertiesWithoutUndo();

            // Obstacle prefab + spawner
            GameObject obstaclePrefab = CreateObstaclePrefab(obstacleMat);
            CreateSpawner(obstaclePrefab);

            // GameManager + UI
            GameObject gameManagerGo = new GameObject("GameManager");
            GameManager gameManager = gameManagerGo.AddComponent<GameManager>();

            TMP_Text scoreText;
            TMP_Text bestScoreText;
            TMP_Text finalScoreText;
            GameObject gameOverPanel;
            BuildUi(gameManager, font, out scoreText, out bestScoreText, out finalScoreText, out gameOverPanel);

            SerializedObject gmSo = new SerializedObject(gameManager);
            SetObject(gmSo, "cameraController", cameraController);
            SetObject(gmSo, "scoreText", scoreText);
            SetObject(gmSo, "bestScoreText", bestScoreText);
            SetObject(gmSo, "finalScoreText", finalScoreText);
            SetObject(gmSo, "gameOverPanel", gameOverPanel);
            SetInt(gmSo, "initialState", (int)GameState.Playing);
            gmSo.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(gameManager);
        }

        private static void CreateGlobalVolume()
        {
            try
            {
                string profilePath = SettingsFolder + "/NeonRunnerVolumeProfile.asset";
                VolumeProfile profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(profilePath);
                if (profile == null)
                {
                    profile = ScriptableObject.CreateInstance<VolumeProfile>();
                    AssetDatabase.CreateAsset(profile, profilePath);

                    Bloom bloom = profile.Add<Bloom>(true);
                    bloom.threshold.Override(0.9f);
                    bloom.intensity.Override(1.2f);
                    bloom.scatter.Override(0.65f);
                    AssetDatabase.AddObjectToAsset(bloom, profile);

                    ColorAdjustments colorAdjustments = profile.Add<ColorAdjustments>(true);
                    colorAdjustments.postExposure.Override(0.2f);
                    colorAdjustments.contrast.Override(18f);
                    colorAdjustments.saturation.Override(20f);
                    AssetDatabase.AddObjectToAsset(colorAdjustments, profile);

                    Vignette vignette = profile.Add<Vignette>(true);
                    vignette.intensity.Override(0.35f);
                    vignette.smoothness.Override(0.4f);
                    AssetDatabase.AddObjectToAsset(vignette, profile);

                    EditorUtility.SetDirty(profile);
                    AssetDatabase.SaveAssets();
                }

                GameObject volumeGo = new GameObject("Global Volume");
                Volume volume = volumeGo.AddComponent<Volume>();
                volume.isGlobal = true;
                volume.priority = 0f;
                volume.sharedProfile = profile;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[NeonRunnerBuilder] Global Volume setup skipped: " + ex.Message);
            }
        }

        private static ParticleSystem CreateCrashFx(Transform parent, Material particleMat)
        {
            GameObject fxGo = new GameObject("CrashFX");
            fxGo.transform.SetParent(parent, false);
            fxGo.transform.localPosition = Vector3.zero;

            ParticleSystem ps = fxGo.AddComponent<ParticleSystem>();
            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.startLifetime = 0.55f;
            main.startSpeed = 7f;
            main.startSize = 0.18f;
            main.startColor = PlayerColor;
            main.maxParticles = 80;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.enabled = true;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)32) });

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.3f;

            ParticleSystemRenderer renderer = fxGo.GetComponent<ParticleSystemRenderer>();
            if (renderer != null && particleMat != null)
            {
                renderer.sharedMaterial = particleMat;
            }
            return ps;
        }

        private static GameObject CreateObstaclePrefab(Material obstacleMat)
        {
            GameObject obstacleGo = new GameObject("Obstacle");
            obstacleGo.tag = "Obstacle";

            BoxCollider box = obstacleGo.AddComponent<BoxCollider>();
            box.isTrigger = true;
            box.center = Vector3.zero;
            box.size = new Vector3(1.2f, 1.2f, 1.2f);

            obstacleGo.AddComponent<ObstacleMover>();

            GameObject visualGo = GameObject.CreatePrimitive(PrimitiveType.Cube);
            visualGo.name = "Visual";
            Collider visualCollider = visualGo.GetComponent<Collider>();
            if (visualCollider != null)
            {
                UnityEngine.Object.DestroyImmediate(visualCollider);
            }
            visualGo.transform.SetParent(obstacleGo.transform, false);
            visualGo.transform.localPosition = Vector3.zero;
            visualGo.transform.localScale = new Vector3(1.2f, 1.2f, 1.2f);
            MeshRenderer renderer = visualGo.GetComponent<MeshRenderer>();
            if (renderer != null && obstacleMat != null)
            {
                renderer.sharedMaterial = obstacleMat;
            }

            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(obstacleGo, PrefabPath);
            UnityEngine.Object.DestroyImmediate(obstacleGo);
            return prefab;
        }

        private static void CreateSpawner(GameObject obstaclePrefab)
        {
            GameObject spawnerGo = new GameObject("ObstacleSpawner");
            ObstacleSpawner spawner = spawnerGo.AddComponent<ObstacleSpawner>();

            SerializedObject so = new SerializedObject(spawner);
            SerializedProperty prefabsProp = so.FindProperty("obstaclePrefabs");
            if (prefabsProp != null)
            {
                prefabsProp.arraySize = 1;
                prefabsProp.GetArrayElementAtIndex(0).objectReferenceValue = obstaclePrefab;
            }
            SerializedProperty lanesProp = so.FindProperty("lanePositions");
            if (lanesProp != null)
            {
                lanesProp.arraySize = 3;
                lanesProp.GetArrayElementAtIndex(0).floatValue = -3f;
                lanesProp.GetArrayElementAtIndex(1).floatValue = 0f;
                lanesProp.GetArrayElementAtIndex(2).floatValue = 3f;
            }
            SetFloat(so, "spawnZ", 65f);
            SetFloat(so, "spawnY", 0.75f);
            SetBool(so, "useLanes", true);
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void BuildUi(
            GameManager gameManager,
            TMP_FontAsset font,
            out TMP_Text scoreText,
            out TMP_Text bestScoreText,
            out TMP_Text finalScoreText,
            out GameObject gameOverPanel)
        {
            GameObject canvasGo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            Canvas canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1080f, 1920f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

            // ScoreText (top-center)
            RectTransform scoreRt = CreateUiRect(
                "ScoreText", canvasGo.transform,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -70f), new Vector2(900f, 110f));
            scoreText = CreateTmp(scoreRt, "SCORE 0", 64f, TextAlignmentOptions.Center, PlayerColor, font);

            // BestScoreText (below score)
            RectTransform bestRt = CreateUiRect(
                "BestScoreText", canvasGo.transform,
                new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
                new Vector2(0f, -170f), new Vector2(900f, 70f));
            bestScoreText = CreateTmp(bestRt, "BEST 0", 36f, TextAlignmentOptions.Center, new Color(0.65f, 0.9f, 1f, 1f), font);

            // GameOverPanel (full-screen dim)
            RectTransform panelRt = CreateUiRect(
                "GameOverPanel", canvasGo.transform,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f),
                Vector2.zero, Vector2.zero);
            Image panelImage = panelRt.gameObject.AddComponent<Image>();
            panelImage.color = new Color(0.02f, 0.03f, 0.08f, 0.86f);
            gameOverPanel = panelRt.gameObject;

            RectTransform finalRt = CreateUiRect(
                "FinalScoreText", panelRt,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 140f), new Vector2(900f, 260f));
            finalScoreText = CreateTmp(finalRt, "SCORE 0\nBEST 0", 64f, TextAlignmentOptions.Center, Color.white, font);

            RectTransform buttonRt = CreateUiRect(
                "RestartButton", panelRt,
                new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, -160f), new Vector2(480f, 150f));
            Image buttonImage = buttonRt.gameObject.AddComponent<Image>();
            buttonImage.color = ObstacleColor;
            Button button = buttonRt.gameObject.AddComponent<Button>();
            button.targetGraphic = buttonImage;
            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(1f, 0.45f, 0.65f, 1f);
            colors.pressedColor = new Color(0.8f, 0.1f, 0.35f, 1f);
            button.colors = colors;

            if (gameManager != null)
            {
                UnityEventTools.AddPersistentListener(button.onClick, new UnityEngine.Events.UnityAction(gameManager.RestartGame));
            }

            RectTransform labelRt = CreateUiRect(
                "Label", buttonRt,
                Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f),
                Vector2.zero, Vector2.zero);
            TextMeshProUGUI label = CreateTmp(labelRt, "RESTART", 52f, TextAlignmentOptions.Center, Color.white, font);
            label.fontStyle = FontStyles.Bold;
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

        private static TextMeshProUGUI CreateTmp(
            RectTransform rt, string text, float fontSize, TextAlignmentOptions alignment, Color color, TMP_FontAsset font)
        {
            TextMeshProUGUI tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
            tmp.text = text;
            tmp.fontSize = fontSize;
            tmp.alignment = alignment;
            tmp.color = color;
            tmp.raycastTarget = false;
            if (font != null)
            {
                tmp.font = font;
            }
            return tmp;
        }

        private static void BuildApk()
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
                EditorApplication.Exit(1);
                return;
            }

            Debug.Log("[NeonRunnerBuilder] Android build succeeded. apk=" + outputPath
                + ", size=" + summary.totalSize + " bytes, time=" + summary.totalTime);
        }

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
            if (prop == null)
            {
                return;
            }
            prop.floatValue = value;
        }

        private static void SetBool(SerializedObject so, string propertyName, bool value)
        {
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop == null)
            {
                return;
            }
            prop.boolValue = value;
        }

        private static void SetString(SerializedObject so, string propertyName, string value)
        {
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop == null)
            {
                return;
            }
            prop.stringValue = value;
        }

        private static void SetInt(SerializedObject so, string propertyName, int value)
        {
            SerializedProperty prop = so.FindProperty(propertyName);
            if (prop == null)
            {
                return;
            }
            prop.enumValueIndex = value;
        }
    }
}
