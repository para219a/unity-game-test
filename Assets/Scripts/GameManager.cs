using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public enum GameState
{
    Ready,
    Playing,
    Paused,
    GameOver
}

/// <summary>
/// Central game flow: Ready -> Playing -> (Paused) -> GameOver, score/coins/hearts,
/// dirty-checked HUD updates (review #6), 60fps + portrait orientation enforcement,
/// fever gauge/mode (seq 645), settings-driven jump hint, safe-area friendly HUD.
/// </summary>
public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    private const string BestScoreKey = "KIKI_RUNNER_BEST_SCORE";

    [Header("State")]
    [SerializeField] private GameState initialState = GameState.Ready;

    [Header("Score & Difficulty")]
    [SerializeField] private float baseSpeed = 13f;
    [SerializeField] private float maxSpeed = 24f;
    [SerializeField] private float speedRampSeconds = 55f;
    [SerializeField] private float scorePerMeter = 1f;
    [SerializeField] private float readyScrollSpeed = 4f;

    [Header("Hearts")]
    [SerializeField] private int maxHearts = 3;

    [Header("Fever")]
    [SerializeField] private float feverCoinGain = 5.5f;
    [SerializeField] private float feverDodgeGain = 7f;
    [SerializeField] private float feverDuration = 8f;
    [SerializeField] private float feverSpeedBoost = 1.16f;
    [SerializeField] private float feverScoreMultiplier = 2f;
    [SerializeField] private int feverCoinBonus = 50;
    [SerializeField] private int feverDodgeBonus = 15;

    [Header("References")]
    [SerializeField] private CameraController cameraController;
    [SerializeField] private PlayerController playerController;
    [SerializeField] private ObstacleSpawner obstacleSpawner;
    [SerializeField] private SoundFx soundFx;
    [SerializeField] private StageThemeController stageTheme;
    [SerializeField] private ParticleSystem coinSparkleFx;
    [SerializeField] private Renderer feverAuraRenderer;

    [Header("HUD")]
    [SerializeField] private Text scoreText;
    [SerializeField] private Text bestScoreText;
    [SerializeField] private Text coinText;
    [SerializeField] private GameObject hudScores;
    [SerializeField] private Image[] heartIcons;
    [SerializeField] private Image feverFill;
    [SerializeField] private Text feverText;
    [SerializeField] private GameObject jumpHint;
    [SerializeField] private Text jumpHintLabel;
    [SerializeField] private GameObject readyPanel;
    [SerializeField] private GameObject gameOverPanel;
    [SerializeField] private GameObject pausePanel;
    [SerializeField] private Text finalScoreText;
    [SerializeField] private Text finalBestText;
    [SerializeField] private Button startButton;
    [SerializeField] private Button pauseButton;
    [SerializeField] private Button resumeButton;
    [SerializeField] private Button restartButton;

    public GameState CurrentState { get; private set; } = GameState.Ready;
    public int CurrentScore { get; private set; }
    public int Coins { get; private set; }
    public int Hearts { get; private set; }
    public int BestScore { get; private set; }
    public float CurrentSpeed { get; private set; }
    public float DifficultyT { get; private set; }
    /// <summary>Cumulative distance travelled while playing — drives the 3D track curvature phase.</summary>
    public float Travelled { get; private set; }
    /// <summary>Fever gauge 0..100.</summary>
    public float FeverGauge { get; private set; }
    public bool FeverActive { get; private set; }
    public float FeverTimeLeft { get; private set; }
    public PlayerController Player { get { return playerController; } }
    public CameraController CameraController { get { return cameraController; } }
    public SoundFx Sfx { get { return soundFx; } }

    /// <summary>World scroll speed (obstacles/coins/road/scenery) including the fever boost.</summary>
    public float WorldSpeed
    {
        get { return CurrentSpeed * (FeverActive ? feverSpeedBoost : 1f); }
    }

    private float scoreFloat;
    private float elapsedPlayingTime;

    // Dirty-check caches so the HUD text is only rebuilt when the integer value changes (review #6).
    private int lastScore = -1;
    private int lastCoins = -1;
    private int lastHearts = -1;
    private int lastBest = -1;
    private int lastFeverPct = -1;
    private bool lastFeverActive;

    private MaterialPropertyBlock auraBlock;
    private Vector3 auraBaseScale = Vector3.one;
    private bool auraBaseCached;
    private MenuController menuController;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        // 60 fps target with v-sync disabled (review #3).
        Application.targetFrameRate = 60;
        QualitySettings.vSyncCount = 0;
        Time.fixedDeltaTime = 1f / 60f;
        Time.timeScale = 1f;

        // Portrait-only, never upside-down / landscape (fix for the 180-degree flipped first launch).
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
        Screen.orientation = ScreenOrientation.Portrait;
        Screen.autorotateToPortrait = true;
        Screen.autorotateToPortraitUpsideDown = false;
        Screen.autorotateToLandscapeLeft = false;
        Screen.autorotateToLandscapeRight = false;

        if (cameraController == null && Camera.main != null)
        {
            cameraController = Camera.main.GetComponent<CameraController>();
        }
        if (playerController == null)
        {
            playerController = FindObjectOfType<PlayerController>();
        }
        if (obstacleSpawner == null)
        {
            obstacleSpawner = FindObjectOfType<ObstacleSpawner>();
        }
        if (soundFx == null)
        {
            soundFx = FindObjectOfType<SoundFx>();
        }

        BestScore = PlayerPrefs.GetInt(BestScoreKey, 0);
        Hearts = maxHearts;
        Coins = 0;
        CurrentScore = 0;
        scoreFloat = 0f;
        elapsedPlayingTime = 0f;
        DifficultyT = 0f;
        Travelled = 0f;
        CurrentSpeed = readyScrollSpeed;
        FeverGauge = 0f;
        FeverActive = false;
        FeverTimeLeft = 0f;

        VibrationHelper.Init();

        // v1.1.3: restore the Plumberry character chosen on the character board (defaults to Kiki).
        ApplyCharacter(SettingsStore.SelectedCharacter);
    }

    /// <summary>Applies the chosen Plumberry character id (v1.1.3) to the player model/animator.</summary>
    public void ApplyCharacter(string characterId)
    {
        if (playerController == null)
        {
            playerController = FindObjectOfType<PlayerController>();
        }
        if (playerController != null)
        {
            playerController.ApplyCharacter(CharacterCatalog.IndexOrZero(characterId));
        }
    }

    private void Start()
    {
        SetState(initialState);
        CurrentSpeed = initialState == GameState.Ready ? readyScrollSpeed : baseSpeed;
        RefreshHud(true);
        RefreshPanels();
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void Update()
    {
        if (CurrentState == GameState.Playing)
        {
            float dt = Time.deltaTime;
            elapsedPlayingTime += dt;
            DifficultyT = Mathf.Clamp01(elapsedPlayingTime / Mathf.Max(0.01f, speedRampSeconds));
            CurrentSpeed = Mathf.Lerp(baseSpeed, maxSpeed, DifficultyT);

            if (FeverActive)
            {
                FeverTimeLeft -= dt;
                if (FeverTimeLeft <= 0f)
                {
                    EndFever();
                }
            }

            float world = WorldSpeed;
            Travelled += world * dt;
            float scoreGain = world * dt * scorePerMeter * (FeverActive ? feverScoreMultiplier : 1f);
            scoreFloat += scoreGain;

            int newScore = Mathf.FloorToInt(scoreFloat);
            if (newScore != CurrentScore)
            {
                CurrentScore = newScore;
                // v1.1.2 #9: switch the stage theme every 10,000 points.
                if (stageTheme != null)
                {
                    stageTheme.ReportScore(CurrentScore);
                }
            }
            RefreshHud(false);
        }
        else if (CurrentState == GameState.Ready)
        {
            CurrentSpeed = readyScrollSpeed;
            if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return))
            {
                OnStartPressed();
            }
        }
    }

    // ---- UI button handlers (wired as persistent UnityEvents by NeonRunnerBuilder) ----

    public void OnStartPressed()
    {
        if (CurrentState != GameState.Ready)
        {
            return;
        }
        if (soundFx != null)
        {
            soundFx.PlayButton();
        }
        VibrationHelper.Tap();

        Time.timeScale = 1f;
        scoreFloat = 0f;
        CurrentScore = 0;
        elapsedPlayingTime = 0f;
        DifficultyT = 0f;
        Coins = 0;
        Hearts = maxHearts;
        CurrentSpeed = baseSpeed;
        Travelled = 0f;
        FeverGauge = 0f;
        FeverActive = false;
        FeverTimeLeft = 0f;

        // v1.1.2: a new run clears the one-submission-per-run lock.
        if (menuController == null)
        {
            menuController = FindObjectOfType<MenuController>();
        }
        if (menuController != null)
        {
            menuController.ResetSubmitForNewRun();
        }

        SetState(GameState.Playing);
        if (playerController != null)
        {
            playerController.OnGameStarted();
        }
        if (obstacleSpawner != null)
        {
            obstacleSpawner.BeginRun();
        }
        RefreshHud(true);
        RefreshPanels();
    }

    public void OnPausePressed()
    {
        if (CurrentState != GameState.Playing)
        {
            return;
        }
        if (soundFx != null)
        {
            soundFx.PlayButton();
        }
        VibrationHelper.Tap();
        Time.timeScale = 0f;
        CurrentSpeed = 0f;
        SetState(GameState.Paused);
        RefreshPanels();
    }

    public void OnResumePressed()
    {
        if (CurrentState != GameState.Paused)
        {
            return;
        }
        if (soundFx != null)
        {
            soundFx.PlayButton();
            // v1.1.2 #11: resuming from pause re-checks silent mode / headset and restarts BGM immediately.
            soundFx.RefreshAudioNow();
        }
        VibrationHelper.Tap();
        Time.timeScale = 1f;
        SetState(GameState.Playing);
        RefreshHud(true);
        RefreshPanels();
        // v1.1.3 (#50095, #50143): after toggling the jump option in the pause menu the play view could
        // come back clipped/blank — re-assert the canvas/safe-area/camera/panel invariants on resume.
        RecoverViewState("OnResumePressed");
    }

    /// <summary>
    /// v1.1.3 (#50095, #50143): real-device reports said that changing the jump option while paused could
    /// leave the whole play view clipped or blank after closing the settings. Nothing here changes normal
    /// play — it only re-asserts the canvas/safe-area/camera/panel invariants and logs diagnostics.
    /// </summary>
    public void RecoverViewState(string context)
    {
        Canvas.ForceUpdateCanvases();
        SafeAreaFitter.ApplyAll();

        Camera cam = cameraController != null ? cameraController.GetComponent<Camera>() : null;
        if (cam == null)
        {
            cam = Camera.main;
        }
        if (cam != null)
        {
            cam.enabled = true;
            cam.rect = new Rect(0f, 0f, 1f, 1f);
            cam.orthographic = false;
            float fov = cam.fieldOfView;
            if (float.IsNaN(fov) || float.IsInfinity(fov) || fov < 10f || fov > 120f)
            {
                cam.fieldOfView = 50f;
            }
        }

        Canvas canvas = FindObjectOfType<Canvas>();
        if (canvas != null)
        {
            canvas.enabled = true;
            canvas.transform.localScale = Vector3.one;
            canvas.transform.localPosition = Vector3.zero;
            canvas.transform.localRotation = Quaternion.identity;
        }

        RefreshPanels();
        if (menuController == null)
        {
            menuController = FindObjectOfType<MenuController>();
        }
        if (menuController != null)
        {
            menuController.EnsurePanelState(context);
        }

        Debug.Log("[GameManager] " + context
            + " Screen=" + Screen.width + "x" + Screen.height
            + " safeArea=" + Screen.safeArea
            + " cam=" + (cam != null ? ("enabled=" + cam.enabled + " rect=" + cam.rect + " ortho=" + cam.orthographic + " fov=" + cam.fieldOfView.ToString("F1")) : "null")
            + " canvas=" + (canvas != null ? ("enabled=" + canvas.enabled + " mode=" + canvas.renderMode + " scale=" + canvas.scaleFactor.ToString("F2")) : "null")
            + " panels=[ready=" + (readyPanel != null && readyPanel.activeSelf)
            + ", pause=" + (pausePanel != null && pausePanel.activeSelf)
            + ", gameover=" + (gameOverPanel != null && gameOverPanel.activeSelf) + "]");
    }

    public void OnRestartPressed()
    {
        if (soundFx != null)
        {
            soundFx.PlayButton();
        }
        VibrationHelper.Tap();
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    // ---- Gameplay callbacks ----

    /// <summary>Loses one heart. Returns true while at least one heart remains.</summary>
    public bool LoseHeart()
    {
        Hearts = Mathf.Max(0, Hearts - 1);
        RefreshHud(true);
        if (soundFx != null)
        {
            soundFx.PlayHeartLoss();
        }
        return Hearts > 0;
    }

    public void CollectCoin(Vector3 worldPosition)
    {
        Coins++;
        if (FeverActive)
        {
            // Fever coin bonus (+50 score per coin).
            scoreFloat += feverCoinBonus;
        }
        AddFever(feverCoinGain);
        RefreshHud(false);
        if (soundFx != null)
        {
            soundFx.PlayCoin();
        }
        VibrationHelper.Coin();
        if (coinSparkleFx != null)
        {
            coinSparkleFx.transform.position = worldPosition;
            coinSparkleFx.Clear();
            coinSparkleFx.Play();
        }
    }

    /// <summary>Called by ObstacleMover when an obstacle has passed the player without hitting.</summary>
    public void NotifyObstaclePassed()
    {
        if (CurrentState != GameState.Playing)
        {
            return;
        }
        if (FeverActive)
        {
            scoreFloat += feverDodgeBonus;
        }
        AddFever(feverDodgeGain);
    }

    /// <summary>Adds fever gauge; reaching 100% starts the fever mode.</summary>
    public void AddFever(float amount)
    {
        if (CurrentState != GameState.Playing || FeverActive || amount <= 0f)
        {
            return;
        }
        FeverGauge = Mathf.Clamp(FeverGauge + amount, 0f, 100f);
        if (FeverGauge >= 100f)
        {
            StartFever();
        }
        RefreshHud(true);
    }

    private void StartFever()
    {
        FeverActive = true;
        FeverTimeLeft = feverDuration;
        FeverGauge = 100f;
        if (soundFx != null)
        {
            soundFx.PlayFever();
        }
        VibrationHelper.Fever();
        RefreshHud(true);
    }

    private void EndFever()
    {
        FeverActive = false;
        FeverTimeLeft = 0f;
        FeverGauge = 0f;
        RefreshHud(true);
    }

    public void GameOver()
    {
        if (CurrentState == GameState.GameOver)
        {
            return;
        }

        FeverActive = false;
        FeverTimeLeft = 0f;

        if (CurrentScore > BestScore)
        {
            BestScore = CurrentScore;
            PlayerPrefs.SetInt(BestScoreKey, BestScore);
            PlayerPrefs.Save();
        }

        SetState(GameState.GameOver);
        CurrentSpeed = 0f;
        if (soundFx != null)
        {
            soundFx.PlayCrash();
        }
        RefreshHud(true);
        RefreshPanels();
        // NOTE: timeScale stays 1 on GameOver so Kiki's @pain pose and the front-orbit camera
        // (which uses unscaled time) stay alive. Gameplay movers stop because state != Playing.
    }

    private void SetState(GameState nextState)
    {
        CurrentState = nextState;
    }

    /// <summary>Public refresh for MenuController (e.g. after the jump-mode setting changed).</summary>
    public void RefreshUi()
    {
        RefreshPanels();
    }

    public void PlayUiSound()
    {
        if (soundFx != null)
        {
            soundFx.PlayButton();
        }
    }

    private void RefreshHud(bool force)
    {
        if (scoreText != null && (force || CurrentScore != lastScore))
        {
            lastScore = CurrentScore;
            scoreText.text = CurrentScore.ToString("N0");
        }

        if (coinText != null && (force || Coins != lastCoins))
        {
            lastCoins = Coins;
            coinText.text = Coins.ToString("N0");
        }

        if (bestScoreText != null && (force || BestScore != lastBest))
        {
            lastBest = BestScore;
            bestScoreText.text = "최고 " + BestScore.ToString("N0");
        }

        if (heartIcons != null && (force || Hearts != lastHearts))
        {
            lastHearts = Hearts;
            for (int i = 0; i < heartIcons.Length; i++)
            {
                if (heartIcons[i] == null)
                {
                    continue;
                }
                heartIcons[i].color = i < Hearts
                    ? Color.white
                    : new Color(0.72f, 0.74f, 0.82f, 0.45f);
            }
        }

        int pct = Mathf.RoundToInt(FeverGauge);
        if (force || pct != lastFeverPct || FeverActive != lastFeverActive)
        {
            lastFeverPct = pct;
            lastFeverActive = FeverActive;
            if (feverFill != null)
            {
                feverFill.fillAmount = Mathf.Clamp01(FeverGauge / 100f);
            }
            if (feverText != null)
            {
                feverText.text = FeverActive ? "ON!" : pct + "%";
            }
            UpdateFeverAura();
        }
    }

    /// <summary>Translucent rainbow aura behind Kiki — brightness/size follow the fever gauge.</summary>
    private void UpdateFeverAura()
    {
        if (feverAuraRenderer == null)
        {
            return;
        }
        if (!auraBaseCached)
        {
            auraBaseCached = true;
            auraBaseScale = feverAuraRenderer.transform.localScale;
        }
        float gauge01 = Mathf.Clamp01(FeverGauge / 100f);
        bool show = FeverActive || FeverGauge > 1.5f;
        feverAuraRenderer.enabled = show;
        if (!show)
        {
            feverAuraRenderer.transform.localScale = auraBaseScale * 0.85f;
            return;
        }
        float alpha = FeverActive ? 0.75f : Mathf.Lerp(0.18f, 0.55f, gauge01);
        if (auraBlock == null)
        {
            auraBlock = new MaterialPropertyBlock();
        }
        feverAuraRenderer.GetPropertyBlock(auraBlock);
        auraBlock.SetColor("_BaseColor", new Color(1f, 1f, 1f, alpha));
        feverAuraRenderer.SetPropertyBlock(auraBlock);
        float scale = FeverActive ? 1.12f : Mathf.Lerp(0.88f, 1.04f, gauge01);
        feverAuraRenderer.transform.localScale = auraBaseScale * scale;
    }

    private void RefreshPanels()
    {
        if (readyPanel != null)
        {
            readyPanel.SetActive(CurrentState == GameState.Ready);
        }
        if (gameOverPanel != null)
        {
            gameOverPanel.SetActive(CurrentState == GameState.GameOver);
        }
        if (pausePanel != null)
        {
            pausePanel.SetActive(CurrentState == GameState.Paused);
        }
        if (pauseButton != null)
        {
            pauseButton.gameObject.SetActive(CurrentState == GameState.Playing || CurrentState == GameState.Paused);
        }
        if (hudScores != null)
        {
            // v1.1.2 #1/#6: coin, hearts, fever and score card are only shown while Playing/Paused.
            // Ready hides them (no crowding with 설정/순위) and GameOver hides them (no fever % over the title).
            hudScores.SetActive(CurrentState == GameState.Playing || CurrentState == GameState.Paused);
        }
        if (jumpHint != null)
        {
            jumpHint.SetActive(CurrentState == GameState.Playing);
        }
        if (jumpHintLabel != null)
        {
            jumpHintLabel.text = SettingsStore.SwipeJumpOn ? "위로 스와이프" : "화면 톡 치기";
        }
        if (finalScoreText != null)
        {
            finalScoreText.text = "점수 " + CurrentScore.ToString("N0");
        }
        if (finalBestText != null)
        {
            finalBestText.text = "최고 " + BestScore.ToString("N0");
        }
    }

    /// <summary>
    /// Edit-mode helper used by NeonRunnerBuilder's in-editor screenshot capture.
    /// Syncs the HUD and panels to an arbitrary snapshot state without running Update().
    /// </summary>
    public void EditorCaptureSetState(GameState state, int hearts, int coins, int score, float feverGauge, bool feverActive)
    {
        CurrentState = state;
        Hearts = Mathf.Max(0, hearts);
        Coins = coins;
        CurrentScore = score;
        scoreFloat = score;
        BestScore = Mathf.Max(BestScore, score);
        FeverGauge = Mathf.Clamp(feverGauge, 0f, 100f);
        FeverActive = feverActive;
        FeverTimeLeft = feverActive ? feverDuration : 0f;
        RefreshHud(true);
        RefreshPanels();
    }
}
