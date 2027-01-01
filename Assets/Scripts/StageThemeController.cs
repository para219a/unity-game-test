using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// v1.1.2 #9: changes the background theme every 10,000 points.
///   0 ~  9,999 : pastel spring / cherry-blossom day (original look)
///  10,000 ~ 19,999 : golden sunset
///  20,000 ~ 29,999 : pastel starry night (moon + stars)
///  30,000+ : rainbow festival (rainbow + confetti)
/// Sky gradient, fog, ambient, lights, sun and the road/land/tree/cloud tints cross-fade over 1.2s,
/// and a short entry banner ("노을 스테이지 진입!" etc.) is shown for 2.4s.
/// Obstacles and coins are never tinted so their visibility stays identical in every stage.
/// </summary>
public class StageThemeController : MonoBehaviour
{
    private const float TransitionSeconds = 1.2f;
    private const float BannerSeconds = 2.4f;
    private const int SkyWidth = 64;
    private const int SkyHeight = 256;

    private sealed class Theme
    {
        public string banner;
        public Color bannerPill;
        public Color skyTop;
        public Color skyMid;
        public Color skyBottom;
        public Color fog;
        public Color cameraBg;
        public Color ambient;
        public Color sunColor;
        public float sunIntensity;
        public Color fillColor;
        public float fillIntensity;
        public Color roadTint;
        public Color landTint;
        public Color treeTint;
        public Color cloudTint;
        public Vector3 sunPos;
        public Vector3 sunScale;
        public bool moon;
        public bool stars;
        public bool confetti;
        public float rainbowScale;

        public static Theme Lerp(Theme a, Theme b, float t)
        {
            Theme r = new Theme();
            r.banner = b.banner;
            r.bannerPill = Color.Lerp(a.bannerPill, b.bannerPill, t);
            r.skyTop = Color.Lerp(a.skyTop, b.skyTop, t);
            r.skyMid = Color.Lerp(a.skyMid, b.skyMid, t);
            r.skyBottom = Color.Lerp(a.skyBottom, b.skyBottom, t);
            r.fog = Color.Lerp(a.fog, b.fog, t);
            r.cameraBg = Color.Lerp(a.cameraBg, b.cameraBg, t);
            r.ambient = Color.Lerp(a.ambient, b.ambient, t);
            r.sunColor = Color.Lerp(a.sunColor, b.sunColor, t);
            r.sunIntensity = Mathf.Lerp(a.sunIntensity, b.sunIntensity, t);
            r.fillColor = Color.Lerp(a.fillColor, b.fillColor, t);
            r.fillIntensity = Mathf.Lerp(a.fillIntensity, b.fillIntensity, t);
            r.roadTint = Color.Lerp(a.roadTint, b.roadTint, t);
            r.landTint = Color.Lerp(a.landTint, b.landTint, t);
            r.treeTint = Color.Lerp(a.treeTint, b.treeTint, t);
            r.cloudTint = Color.Lerp(a.cloudTint, b.cloudTint, t);
            r.sunPos = Vector3.Lerp(a.sunPos, b.sunPos, t);
            r.sunScale = Vector3.Lerp(a.sunScale, b.sunScale, t);
            r.moon = t >= 0.5f ? b.moon : a.moon;
            r.stars = t >= 0.5f ? b.stars : a.stars;
            r.confetti = t >= 0.5f ? b.confetti : a.confetti;
            r.rainbowScale = Mathf.Lerp(a.rainbowScale, b.rainbowScale, t);
            return r;
        }

        public static Theme Copy(Theme a)
        {
            return Lerp(a, a, 0f);
        }
    }

    [Header("Scene references (wired by NeonRunnerBuilder)")]
    [SerializeField] private Camera targetCamera;
    [SerializeField] private Material skySourceMaterial;
    [SerializeField] private Renderer[] skyRenderers;
    [SerializeField] private Light sunLight;
    [SerializeField] private Light fillLight;
    [SerializeField] private Renderer sunRenderer;
    [SerializeField] private GameObject moonObject;
    [SerializeField] private GameObject starsRoot;
    [SerializeField] private GameObject confettiRoot;
    [SerializeField] private Transform rainbowRoot;

    [Header("Tinted scenery materials (base colour * stage tint)")]
    [SerializeField] private Material[] roadMaterials;
    [SerializeField] private Material[] landMaterials;
    [SerializeField] private Material[] treeMaterials;
    [SerializeField] private Material[] cloudMaterials;

    [Header("Stage banner UI")]
    [SerializeField] private CanvasGroup bannerGroup;
    [SerializeField] private Image bannerPill;
    [SerializeField] private Text bannerText;

    private Theme[] themes;
    private Theme displayTheme;
    private Theme fromTheme;
    private Theme toTheme;
    private float transitionT = 1f;
    private int currentStage = 0;
    private float bannerTimer;

    private Material skyInstance;
    private Texture2D skyTexture;
    private Color32[] skyPixels;
    private Material sunInstance;

    private Color[] roadBase;
    private Color[] landBase;
    private Color[] treeBase;
    private Color[] cloudBase;

    private bool initialized;

    private void Awake()
    {
        EnsureInitialized();
    }

    private void EnsureInitialized()
    {
        if (initialized)
        {
            return;
        }
        initialized = true;
        themes = BuildThemes();

        roadBase = ReadBaseColors(roadMaterials);
        landBase = ReadBaseColors(landMaterials);
        treeBase = ReadBaseColors(treeMaterials);
        cloudBase = ReadBaseColors(cloudMaterials);

        if (skySourceMaterial != null)
        {
            skyInstance = new Material(skySourceMaterial);
            skyTexture = new Texture2D(SkyWidth, SkyHeight, TextureFormat.RGBA32, false);
            skyTexture.wrapMode = TextureWrapMode.Clamp;
            skyTexture.filterMode = FilterMode.Bilinear;
            skyPixels = new Color32[SkyWidth * SkyHeight];
            skyInstance.SetTexture("_BaseMap", skyTexture);
            if (skyRenderers != null)
            {
                for (int i = 0; i < skyRenderers.Length; i++)
                {
                    if (skyRenderers[i] != null)
                    {
                        skyRenderers[i].sharedMaterial = skyInstance;
                    }
                }
            }
        }

        if (sunRenderer != null && sunRenderer.sharedMaterial != null)
        {
            sunInstance = new Material(sunRenderer.sharedMaterial);
            sunRenderer.sharedMaterial = sunInstance;
        }

        currentStage = 0;
        displayTheme = Theme.Copy(themes[0]);
        fromTheme = displayTheme;
        toTheme = displayTheme;
        transitionT = 1f;
        ApplyTheme(displayTheme);

        if (bannerGroup != null)
        {
            bannerGroup.alpha = 0f;
        }
    }

    private static Color[] ReadBaseColors(Material[] materials)
    {
        if (materials == null)
        {
            return new Color[0];
        }
        Color[] result = new Color[materials.Length];
        for (int i = 0; i < materials.Length; i++)
        {
            result[i] = materials[i] != null ? materials[i].GetColor("_BaseColor") : Color.white;
        }
        return result;
    }

    private void Start()
    {
        EnsureInitialized();
    }

    private void Update()
    {
        if (!initialized)
        {
            return;
        }
        float dt = Time.unscaledDeltaTime;

        if (transitionT < 1f && fromTheme != null && toTheme != null)
        {
            transitionT = Mathf.Min(1f, transitionT + dt / TransitionSeconds);
            float s = Mathf.SmoothStep(0f, 1f, transitionT);
            displayTheme = Theme.Lerp(fromTheme, toTheme, s);
            ApplyTheme(displayTheme);
        }

        if (bannerTimer > 0f && bannerGroup != null)
        {
            bannerTimer -= dt;
            float elapsed = BannerSeconds - bannerTimer;
            float alpha = 1f;
            if (elapsed < 0.25f)
            {
                alpha = Mathf.Clamp01(elapsed / 0.25f);
            }
            else if (bannerTimer < 0.4f)
            {
                alpha = Mathf.Clamp01(bannerTimer / 0.4f);
            }
            bannerGroup.alpha = bannerTimer <= 0f ? 0f : Mathf.Clamp01(alpha);
        }
    }

    /// <summary>Called by GameManager whenever the run score changes.</summary>
    public void ReportScore(int score)
    {
        EnsureInitialized();
        if (themes == null)
        {
            return;
        }
        int stage = Mathf.Clamp(score / 10000, 0, themes.Length - 1);
        if (stage == currentStage)
        {
            return;
        }
        fromTheme = Theme.Copy(displayTheme);
        toTheme = themes[stage];
        currentStage = stage;
        transitionT = 0f;
        if (stage > 0)
        {
            ShowBanner(themes[stage]);
        }
    }

    private void ShowBanner(Theme theme)
    {
        if (bannerText != null)
        {
            bannerText.text = theme.banner;
        }
        if (bannerPill != null)
        {
            bannerPill.color = theme.bannerPill;
        }
        if (bannerGroup != null)
        {
            bannerGroup.alpha = 0f;
        }
        bannerTimer = BannerSeconds;
    }

    private void ApplyTheme(Theme theme)
    {
        if (theme == null)
        {
            return;
        }

        // Sky gradient texture
        if (skyInstance != null && skyTexture != null && skyPixels != null)
        {
            Color32 top = theme.skyTop;
            Color32 mid = theme.skyMid;
            Color32 bottom = theme.skyBottom;
            for (int y = 0; y < SkyHeight; y++)
            {
                float t = y / (float)(SkyHeight - 1);
                Color32 c = t < 0.5f
                    ? Color32.Lerp(bottom, mid, t / 0.5f)
                    : Color32.Lerp(mid, top, (t - 0.5f) / 0.5f);
                c.a = 255;
                int row = y * SkyWidth;
                for (int x = 0; x < SkyWidth; x++)
                {
                    skyPixels[row + x] = c;
                }
            }
            skyTexture.SetPixels32(skyPixels);
            skyTexture.Apply(false);
        }

        if (targetCamera != null)
        {
            targetCamera.backgroundColor = theme.cameraBg;
        }

        RenderSettings.fogColor = theme.fog;
        RenderSettings.ambientLight = theme.ambient;

        if (sunLight != null)
        {
            sunLight.color = theme.sunColor;
            sunLight.intensity = theme.sunIntensity;
        }
        if (fillLight != null)
        {
            fillLight.color = theme.fillColor;
            fillLight.intensity = theme.fillIntensity;
        }
        if (sunInstance != null)
        {
            sunInstance.SetColor("_BaseColor", theme.sunColor);
        }
        if (sunRenderer != null)
        {
            sunRenderer.transform.position = theme.sunPos;
            sunRenderer.transform.localScale = theme.sunScale;
        }

        ApplyTint(roadMaterials, roadBase, theme.roadTint);
        ApplyTint(landMaterials, landBase, theme.landTint);
        ApplyTint(treeMaterials, treeBase, theme.treeTint);
        ApplyTint(cloudMaterials, cloudBase, theme.cloudTint);

        if (moonObject != null && moonObject.activeSelf != theme.moon)
        {
            moonObject.SetActive(theme.moon);
        }
        if (starsRoot != null && starsRoot.activeSelf != theme.stars)
        {
            starsRoot.SetActive(theme.stars);
        }
        if (confettiRoot != null && confettiRoot.activeSelf != theme.confetti)
        {
            confettiRoot.SetActive(theme.confetti);
        }
        if (rainbowRoot != null)
        {
            rainbowRoot.localScale = new Vector3(theme.rainbowScale, theme.rainbowScale, 1f);
        }
    }

    private static void ApplyTint(Material[] materials, Color[] bases, Color tint)
    {
        if (materials == null || bases == null)
        {
            return;
        }
        int count = Mathf.Min(materials.Length, bases.Length);
        for (int i = 0; i < count; i++)
        {
            if (materials[i] != null)
            {
                materials[i].SetColor("_BaseColor", bases[i] * tint);
            }
        }
    }

    private static Theme[] BuildThemes()
    {
        Theme[] list = new Theme[4];

        // 0: pastel spring / cherry-blossom day (original v1.1.1 look)
        Theme spring = new Theme();
        spring.banner = "벚꽃 스테이지 시작!";
        spring.bannerPill = new Color(1.00f, 0.56f, 0.72f, 1f);
        spring.skyTop = new Color32(100, 198, 255, 255);
        spring.skyMid = new Color32(170, 228, 255, 255);
        spring.skyBottom = new Color32(228, 247, 255, 255);
        spring.fog = new Color32(207, 234, 255, 255);
        spring.cameraBg = new Color32(143, 216, 255, 255);
        spring.ambient = new Color(0.86f, 0.84f, 0.88f, 1f);
        spring.sunColor = new Color(1f, 0.96f, 0.90f, 1f);
        spring.sunIntensity = 1.15f;
        spring.fillColor = new Color(1f, 0.90f, 0.95f, 1f);
        spring.fillIntensity = 0.78f;
        spring.roadTint = Color.white;
        spring.landTint = Color.white;
        spring.treeTint = Color.white;
        spring.cloudTint = Color.white;
        spring.sunPos = new Vector3(-50f, 54f, 188f);
        spring.sunScale = new Vector3(15f, 15f, 15f);
        spring.moon = false;
        spring.stars = false;
        spring.confetti = false;
        spring.rainbowScale = 1f;
        list[0] = spring;

        // 1: golden sunset (10,000 ~ 19,999)
        Theme sunset = new Theme();
        sunset.banner = "노을 스테이지 진입!";
        sunset.bannerPill = new Color(1.00f, 0.63f, 0.42f, 1f);
        sunset.skyTop = new Color(0.97f, 0.55f, 0.33f, 1f);
        sunset.skyMid = new Color(1.00f, 0.70f, 0.45f, 1f);
        sunset.skyBottom = new Color(1.00f, 0.87f, 0.62f, 1f);
        sunset.fog = new Color(1.00f, 0.78f, 0.60f, 1f);
        sunset.cameraBg = new Color(0.98f, 0.58f, 0.36f, 1f);
        sunset.ambient = new Color(0.95f, 0.80f, 0.74f, 1f);
        sunset.sunColor = new Color(1.00f, 0.86f, 0.52f, 1f);
        sunset.sunIntensity = 1.05f;
        sunset.fillColor = new Color(1.00f, 0.72f, 0.56f, 1f);
        sunset.fillIntensity = 0.55f;
        sunset.roadTint = new Color(1.00f, 0.88f, 0.84f, 1f);
        sunset.landTint = new Color(1.00f, 0.76f, 0.50f, 1f);
        sunset.treeTint = new Color(1.00f, 0.70f, 0.52f, 1f);
        sunset.cloudTint = new Color(1.00f, 0.88f, 0.80f, 1f);
        sunset.sunPos = new Vector3(10f, 32f, 186f);
        sunset.sunScale = new Vector3(40f, 40f, 40f);
        sunset.moon = false;
        sunset.stars = false;
        sunset.confetti = false;
        sunset.rainbowScale = 1f;
        list[1] = sunset;

        // 2: pastel starry night (20,000 ~ 29,999)
        Theme night = new Theme();
        night.banner = "별밤 스테이지 진입!";
        night.bannerPill = new Color(0.48f, 0.42f, 0.88f, 1f);
        night.skyTop = new Color(0.16f, 0.13f, 0.42f, 1f);
        night.skyMid = new Color(0.30f, 0.25f, 0.62f, 1f);
        night.skyBottom = new Color(0.62f, 0.55f, 0.88f, 1f);
        night.fog = new Color(0.42f, 0.36f, 0.70f, 1f);
        night.cameraBg = new Color(0.17f, 0.14f, 0.44f, 1f);
        night.ambient = new Color(0.74f, 0.72f, 0.94f, 1f);
        night.sunColor = new Color(0.70f, 0.72f, 1.00f, 1f);
        night.sunIntensity = 0.55f;
        night.fillColor = new Color(0.72f, 0.70f, 1.00f, 1f);
        night.fillIntensity = 0.55f;
        night.roadTint = new Color(0.80f, 0.74f, 1.00f, 1f);
        night.landTint = new Color(0.50f, 0.50f, 0.80f, 1f);
        night.treeTint = new Color(0.74f, 0.62f, 0.96f, 1f);
        night.cloudTint = new Color(0.50f, 0.50f, 0.78f, 1f);
        night.sunPos = new Vector3(-50f, 54f, 188f);
        night.sunScale = new Vector3(6f, 6f, 6f);
        night.moon = true;
        night.stars = true;
        night.confetti = false;
        night.rainbowScale = 1f;
        list[2] = night;

        // 3: rainbow festival (30,000+)
        Theme festival = new Theme();
        festival.banner = "무지개 축제 진입!";
        festival.bannerPill = new Color(1.00f, 0.56f, 0.72f, 1f);
        festival.skyTop = new Color(1.00f, 0.68f, 0.88f, 1f);
        festival.skyMid = new Color(1.00f, 0.90f, 0.68f, 1f);
        festival.skyBottom = new Color(0.74f, 0.96f, 0.86f, 1f);
        festival.fog = new Color(1.00f, 0.90f, 0.92f, 1f);
        festival.cameraBg = new Color(1.00f, 0.78f, 0.90f, 1f);
        festival.ambient = new Color(0.92f, 0.90f, 0.90f, 1f);
        festival.sunColor = new Color(1.00f, 0.95f, 0.72f, 1f);
        festival.sunIntensity = 1.20f;
        festival.fillColor = new Color(1.00f, 0.92f, 0.98f, 1f);
        festival.fillIntensity = 0.80f;
        festival.roadTint = new Color(1.00f, 0.95f, 0.98f, 1f);
        festival.landTint = new Color(0.95f, 1.00f, 0.90f, 1f);
        festival.treeTint = new Color(1.00f, 0.96f, 0.98f, 1f);
        festival.cloudTint = Color.white;
        festival.sunPos = new Vector3(-50f, 54f, 188f);
        festival.sunScale = new Vector3(15f, 15f, 15f);
        festival.moon = false;
        festival.stars = false;
        festival.confetti = true;
        festival.rainbowScale = 1.3f;
        list[3] = festival;

        return list;
    }
}
