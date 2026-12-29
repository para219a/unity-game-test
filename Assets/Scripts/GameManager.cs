using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum GameState
{
    Ready,
    Playing,
    GameOver
}

public class GameManager : MonoBehaviour
{
    public static GameManager Instance { get; private set; }

    private const string BestScoreKey = "NEON_RUNNER_BEST_SCORE";

    [Header("State")]
    [SerializeField] private GameState initialState = GameState.Playing;
    [SerializeField] private bool pauseTimeOnGameOver = false;

    [Header("Score & Difficulty")]
    [SerializeField] private float scorePerSecond = 10f;
    [SerializeField] private float baseDifficulty = 1f;
    [SerializeField] private float difficultyGrowthPerSecond = 0.04f;
    [SerializeField] private float maxDifficultyMultiplier = 3.5f;

    [Header("References (Optional)")]
    [SerializeField] private CameraController cameraController;

    [Header("UI (TextMeshPro)")]
    [SerializeField] private TMP_Text scoreText;
    [SerializeField] private TMP_Text bestScoreText;
    [SerializeField] private TMP_Text finalScoreText;
    [SerializeField] private GameObject readyPanel;
    [SerializeField] private GameObject gameOverPanel;

    public GameState CurrentState { get; private set; } = GameState.Ready;
    public float DifficultyMultiplier { get; private set; } = 1f;
    public int CurrentScore => Mathf.FloorToInt(score);
    public int BestScore { get; private set; }

    private float score;
    private float elapsedPlayingTime;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        Time.timeScale = 1f;
        BestScore = PlayerPrefs.GetInt(BestScoreKey, 0);
        DifficultyMultiplier = Mathf.Max(0.1f, baseDifficulty);

        if (cameraController == null && Camera.main != null)
        {
            cameraController = Camera.main.GetComponent<CameraController>();
        }
    }

    private void Start()
    {
        SetState(initialState);
        UpdateUI();
    }

    private void Update()
    {
        if (CurrentState == GameState.Ready)
        {
            if (Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetMouseButtonDown(0))
            {
                StartGame();
            }
            return;
        }

        if (CurrentState != GameState.Playing)
        {
            return;
        }

        elapsedPlayingTime += Time.deltaTime;
        score += scorePerSecond * DifficultyMultiplier * Time.deltaTime;
        DifficultyMultiplier = Mathf.Min(
            maxDifficultyMultiplier,
            baseDifficulty + (elapsedPlayingTime * difficultyGrowthPerSecond)
        );

        UpdateUI();
    }

    public void StartGame()
    {
        score = 0f;
        elapsedPlayingTime = 0f;
        DifficultyMultiplier = Mathf.Max(0.1f, baseDifficulty);
        Time.timeScale = 1f;
        SetState(GameState.Playing);
        UpdateUI();
    }

    public void GameOver()
    {
        if (CurrentState == GameState.GameOver)
        {
            return;
        }

        int finalScore = CurrentScore;
        if (finalScore > BestScore)
        {
            BestScore = finalScore;
            PlayerPrefs.SetInt(BestScoreKey, BestScore);
            PlayerPrefs.Save();
        }

        SetState(GameState.GameOver);
        UpdateUI();

        if (cameraController != null)
        {
            cameraController.TriggerShake();
        }

        if (pauseTimeOnGameOver)
        {
            Time.timeScale = 0f;
        }
    }

    public void RestartGame()
    {
        Time.timeScale = 1f;
        SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
    }

    private void SetState(GameState nextState)
    {
        CurrentState = nextState;

        if (readyPanel != null)
        {
            readyPanel.SetActive(nextState == GameState.Ready);
        }

        if (gameOverPanel != null)
        {
            gameOverPanel.SetActive(nextState == GameState.GameOver);
        }
    }

    private void UpdateUI()
    {
        if (scoreText != null)
        {
            scoreText.text = $"SCORE {CurrentScore:N0}";
        }

        if (bestScoreText != null)
        {
            bestScoreText.text = $"BEST {BestScore:N0}";
        }

        if (finalScoreText != null && CurrentState == GameState.GameOver)
        {
            finalScoreText.text = $"SCORE {CurrentScore:N0}\nBEST {BestScore:N0}";
        }
    }
}
