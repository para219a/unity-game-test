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
/// dirty-checked HUD updates (review #6), 60fps + portrait orientation enforcement.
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

    [Header("References")]
    [SerializeField] private CameraController cameraController;
    [SerializeField] private PlayerController playerController;
    [SerializeField] private ObstacleSpawner obstacleSpawner;
    [SerializeField] private SoundFx soundFx;
    [SerializeField] private ParticleSystem coinSparkleFx;

    [Header("HUD")]
    [SerializeField] private Text scoreText;
    [SerializeField] private Text bestScoreText;
    [SerializeField] private Text coinText;
    [SerializeField] private GameObject hudScores;
    [SerializeField] private Image[] heartIcons;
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
    public PlayerController Player { get { return playerController; } }
    public CameraController CameraController { get { return cameraController; } }

    private float scoreFloat;
    private float elapsedPlayingTime;

    // Dirty-check caches so the HUD text is only rebuilt when the integer value changes (review #6).
    private int lastScore = -1;
    private int lastCoins = -1;
    private int lastHearts = -1;
    private int lastBest = -1;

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

        VibrationHelper.Init();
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
            Travelled += CurrentSpeed * dt;
            scoreFloat += CurrentSpeed * dt * scorePerMeter;

            int newScore = Mathf.FloorToInt(scoreFloat);
            if (newScore != CurrentScore)
            {
                CurrentScore = newScore;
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
        }
        VibrationHelper.Tap();
        Time.timeScale = 1f;
        SetState(GameState.Playing);
        RefreshPanels();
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

    public void GameOver()
    {
        if (CurrentState == GameState.GameOver)
        {
            return;
        }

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
            // Hide the big top-centre score on GameOver so Kiki's face / game-over panel stay clean.
            hudScores.SetActive(CurrentState != GameState.GameOver);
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
    /// Edit-mode helper used by NeonRunnerBuilder's optional in-editor screenshot capture.
    /// Syncs the HUD and panels to an arbitrary snapshot state without running Update().
    /// </summary>
    public void EditorCaptureSetState(GameState state, int hearts, int coins, int score)
    {
        CurrentState = state;
        Hearts = Mathf.Max(0, hearts);
        Coins = coins;
        CurrentScore = score;
        scoreFloat = score;
        BestScore = Mathf.Max(BestScore, score);
        RefreshHud(true);
        RefreshPanels();
    }
}
