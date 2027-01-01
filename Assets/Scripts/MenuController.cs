using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Runtime controller for the settings popup (seq 645) and the full-screen leaderboard board
/// (confirmed B plan, seq 841). Lives on the Canvas; the scene builder wires the button/slider
/// listeners and this script finds its widgets by name (no extra scene references to drift).
/// </summary>
public class MenuController : MonoBehaviour
{
    private const int ListFirstRank = 4;
    private const int ListRowCount = 17; // ranks 4..20

    private static readonly string[] RandomAdjectives = new string[]
    {
        "명랑한", "날쌘", "용감한", "폴짝이는", "행복한", "복숭아", "딸기우유", "반짝이는", "토실토실", "구름위"
    };

    private static readonly string[] RandomNouns = new string[]
    {
        "당근이", "토끼", "토깽이", "토끼당", "당근토끼", "토끼공주", "토끼대장"
    };

    private static readonly Color MyRowColor = new Color(1f, 0.80f, 0.88f, 1f);
    private static readonly Color NormalRowColor = Color.white;
    private static readonly Color PodiumEmptyColor = new Color(0.72f, 0.68f, 0.74f, 1f);

    private GameObject settingsPanel;
    private GameObject leaderboardPanel;
    private GameManager gameManager;

    private SwitchToggle bgmToggle;
    private SwitchToggle sfxToggle;
    private SwitchToggle vibrationToggle;
    private SwitchToggle swipeJumpToggle;

    private Slider bgmSlider;
    private Slider sfxSlider;
    private Image bgmFill;
    private Image bgmHandle;
    private Image sfxFill;
    private Image sfxHandle;

    private InputField settingsNicknameInput;
    private InputField boardNicknameInput;

    private Text myBestText;
    private Text myRankText;
    private Text[] podiumName;
    private Text[] podiumScore;
    private Text[] rowRank;
    private Text[] rowName;
    private Text[] rowScore;
    private Image[] rowBg;
    private GameObject[] rowBadge;

    private GameObject pinnedRow;
    private Text pinnedRank;
    private Text pinnedName;
    private Text pinnedScore;

    private Text leaderboardStatusText;
    private Text gameOverStatusText;

    private bool refsReady;
    private bool busy;

    private RabbitScoreList lastList;
    private string stickyStatus;

    // v1.1.2: one-submission-per-run lock (#7)
    private Button registerButton;
    private Button boardSubmitButton;
    private Text registerLabel;
    private Text boardSubmitLabel;
    private bool submittedForRun;
    private int submittedScore;

    // v1.1.2: leaderboard auto-scroll (#4)
    private ScrollRect boardScroll;

    // v1.1.2: help card (#8)
    private const int HelpCardCount = 4;
    private static readonly string[] HelpHeadlines = new string[]
    {
        "손가락으로 좌우로 밀어요",
        "코인은 냠냠, 하트는 3개!",
        "피버 100%면 무적!",
        "최고 점수를 자랑해요!"
    };
    private static readonly string[] HelpBodies = new string[]
    {
        "손가락을 왼쪽·오른쪽으로 밀면 길이 바뀌어요.\n점프는 위로 스와이프! 설정에서 '톡 치기'로도\n바꿀 수 있어요.",
        "코인을 먹으면 점수가 쑥쑥 올라요.\n나무상자·파란 콘·분홍 바리케이드를 피해요.\n부딪히면 하트가 하나씩 줄어요.",
        "코인을 먹고 장애물을 피하면 피버가 차요.\n가득 채우면 8초 동안 무적! 점수도 2배예요.",
        "'내 점수 등록'을 누르면 순위표에 올라가요.\n닉네임은 '랜덤'을 눌러 바꿀 수 있어요."
    };
    private static readonly string[] HelpTips = new string[]
    {
        "", "하트가 0개가 되면 게임 오버!", "무지개 오라가 빙글빙글 빛나요", "1등부터 20등까지 실시간 순위!"
    };

    private GameObject helpPanel;
    private Text helpCounter;
    private Text helpHeadline;
    private Text helpBody;
    private Text helpTip;
    private Button helpPrevButton;
    private Button helpNextButton;
    private Text helpNextLabel;
    private GameObject[] helpIllus;
    private Image[] helpDots;
    private int helpCard;

    // ------------------------------------------------------------------ setup

    private void Awake()
    {
        EnsureRefs();
        ApplySettingsToUi();
        if (settingsPanel != null)
        {
            settingsPanel.SetActive(false);
        }
        if (leaderboardPanel != null)
        {
            leaderboardPanel.SetActive(false);
        }
        if (helpPanel != null)
        {
            helpPanel.SetActive(false);
        }
    }

    private void Start()
    {
        EnsureRefs();
        // v1.1.2 #8: show the 4-card help guide once on the very first launch.
        if (!SettingsStore.HelpSeen)
        {
            SettingsStore.HelpSeen = true;
            ShowHelp(0);
        }
    }

    private static Transform FindDeep(Transform root, string name)
    {
        if (root == null)
        {
            return null;
        }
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

    private GameObject FindPanel(string name)
    {
        Transform t = FindDeep(transform, name);
        return t != null ? t.gameObject : null;
    }

    private T FindComponent<T>(string name) where T : Component
    {
        Transform t = FindDeep(transform, name);
        return t != null ? t.GetComponent<T>() : null;
    }

    private static Image FindChildImage(Transform parent, string name)
    {
        if (parent == null)
        {
            return null;
        }
        Transform t = FindDeep(parent, name);
        return t != null ? t.GetComponent<Image>() : null;
    }

    private void EnsureRefs()
    {
        if (refsReady)
        {
            return;
        }
        refsReady = true;

        if (gameManager == null)
        {
            gameManager = FindObjectOfType<GameManager>();
        }
        settingsPanel = FindPanel("SettingsPanel");
        leaderboardPanel = FindPanel("LeaderboardPanel");

        bgmToggle = FindComponent<SwitchToggle>("SettingBgmToggle");
        sfxToggle = FindComponent<SwitchToggle>("SettingSfxToggle");
        vibrationToggle = FindComponent<SwitchToggle>("SettingVibrationToggle");
        swipeJumpToggle = FindComponent<SwitchToggle>("SettingSwipeJumpToggle");

        bgmSlider = FindComponent<Slider>("SettingBgmSlider");
        sfxSlider = FindComponent<Slider>("SettingSfxSlider");
        bgmFill = FindChildImage(bgmSlider != null ? bgmSlider.transform : null, "Fill");
        bgmHandle = FindChildImage(bgmSlider != null ? bgmSlider.transform : null, "Handle");
        sfxFill = FindChildImage(sfxSlider != null ? sfxSlider.transform : null, "Fill");
        sfxHandle = FindChildImage(sfxSlider != null ? sfxSlider.transform : null, "Handle");

        settingsNicknameInput = FindComponent<InputField>("SettingsNicknameInput");
        boardNicknameInput = FindComponent<InputField>("BoardNicknameInput");

        myBestText = FindComponent<Text>("MyBestText");
        myRankText = FindComponent<Text>("MyRankText");

        podiumName = new Text[3];
        podiumScore = new Text[3];
        for (int i = 0; i < 3; i++)
        {
            podiumName[i] = FindComponent<Text>("PodiumName" + (i + 1));
            podiumScore[i] = FindComponent<Text>("PodiumScore" + (i + 1));
        }

        rowRank = new Text[ListRowCount];
        rowName = new Text[ListRowCount];
        rowScore = new Text[ListRowCount];
        rowBg = new Image[ListRowCount];
        rowBadge = new GameObject[ListRowCount];
        for (int i = 0; i < ListRowCount; i++)
        {
            Transform row = FindDeep(transform, "BoardRow" + i);
            if (row == null)
            {
                continue;
            }
            rowBg[i] = row.GetComponent<Image>();
            rowRank[i] = FindComponentIn(row, "Rank");
            rowName[i] = FindComponentIn(row, "Name");
            rowScore[i] = FindComponentIn(row, "Score");
            Transform badge = FindDeep(row, "Badge");
            rowBadge[i] = badge != null ? badge.gameObject : null;
        }

        pinnedRow = FindPanel("BoardPinnedRow");
        if (pinnedRow != null)
        {
            pinnedRank = FindComponentIn(pinnedRow.transform, "PinnedRank");
            pinnedName = FindComponentIn(pinnedRow.transform, "PinnedName");
            pinnedScore = FindComponentIn(pinnedRow.transform, "PinnedScore");
        }

        leaderboardStatusText = FindComponent<Text>("LeaderboardStatusText");
        gameOverStatusText = FindComponent<Text>("GameOverStatusText");

        boardScroll = FindComponent<ScrollRect>("BoardList");
        registerButton = FindComponent<Button>("RegisterButton");
        boardSubmitButton = FindComponent<Button>("BoardSubmitButton");
        registerLabel = FindLabel(registerButton);
        boardSubmitLabel = FindLabel(boardSubmitButton);

        helpPanel = FindPanel("HelpPanel");
        helpCounter = FindComponent<Text>("HelpCounterText");
        helpHeadline = FindComponent<Text>("HelpHeadline");
        helpBody = FindComponent<Text>("HelpBody");
        helpTip = FindComponent<Text>("HelpTipText");
        helpPrevButton = FindComponent<Button>("HelpPrevButton");
        helpNextButton = FindComponent<Button>("HelpNextButton");
        helpNextLabel = FindComponent<Text>("HelpNextLabel");
        helpIllus = new GameObject[HelpCardCount];
        helpDots = new Image[HelpCardCount];
        for (int i = 0; i < HelpCardCount; i++)
        {
            Transform illus = FindDeep(transform, "HelpIllus" + (i + 1));
            helpIllus[i] = illus != null ? illus.gameObject : null;
            Transform dot = FindDeep(transform, "HelpDot" + i);
            helpDots[i] = dot != null ? dot.GetComponent<Image>() : null;
        }
    }

    private static Text FindLabel(Button button)
    {
        if (button == null)
        {
            return null;
        }
        Transform t = FindDeep(button.transform, "Label");
        return t != null ? t.GetComponent<Text>() : null;
    }

    private static Text FindComponentIn(Transform parent, string name)
    {
        Transform t = FindDeep(parent, name);
        return t != null ? t.GetComponent<Text>() : null;
    }

    // ------------------------------------------------------------------ settings popup

    private void ApplySettingsToUi()
    {
        ApplyToggle(bgmToggle, SettingsStore.BgmOn);
        ApplyToggle(sfxToggle, SettingsStore.SfxOn);
        ApplyToggle(vibrationToggle, SettingsStore.VibrationOn);
        ApplyToggle(swipeJumpToggle, SettingsStore.SwipeJumpOn);

        if (bgmSlider != null)
        {
            bgmSlider.SetValueWithoutNotify(SettingsStore.BgmVolume);
        }
        if (sfxSlider != null)
        {
            sfxSlider.SetValueWithoutNotify(SettingsStore.SfxVolume);
        }
        UpdateSliderEnabledVisual(SettingsStore.BgmOn, bgmSlider, bgmFill, bgmHandle);
        UpdateSliderEnabledVisual(SettingsStore.SfxOn, sfxSlider, sfxFill, sfxHandle);
        SyncNicknameFieldsFromStore();
    }

    private static void ApplyToggle(SwitchToggle toggle, bool on)
    {
        if (toggle != null)
        {
            toggle.SetOn(on);
        }
    }

    private static void UpdateSliderEnabledVisual(bool enabled, Slider slider, Image fill, Image handle)
    {
        if (slider != null)
        {
            slider.interactable = enabled;
        }
        if (fill != null)
        {
            fill.color = enabled ? new Color32(255, 143, 184, 255) : new Color(0.80f, 0.80f, 0.84f, 0.80f);
        }
        if (handle != null)
        {
            handle.color = enabled ? Color.white : new Color(0.84f, 0.84f, 0.88f, 0.90f);
        }
    }

    private void SyncNicknameFieldsFromStore()
    {
        string nick = SettingsStore.Nickname;
        if (settingsNicknameInput != null && settingsNicknameInput.text != nick)
        {
            settingsNicknameInput.text = nick;
        }
        if (boardNicknameInput != null && boardNicknameInput.text != nick)
        {
            boardNicknameInput.text = nick;
        }
    }

    public void OnOpenSettings()
    {
        EnsureRefs();
        if (leaderboardPanel != null)
        {
            leaderboardPanel.SetActive(false);
        }
        if (helpPanel != null)
        {
            helpPanel.SetActive(false);
        }
        if (settingsPanel != null)
        {
            settingsPanel.SetActive(true);
        }
        ApplySettingsToUi();
        PlayUiSound();
    }

    public void OnCloseSettings()
    {
        EnsureRefs();
        if (settingsPanel != null)
        {
            settingsPanel.SetActive(false);
        }
        PlayUiSound();
    }

    public void OnBgmToggle()
    {
        EnsureRefs();
        SettingsStore.BgmOn = !SettingsStore.BgmOn;
        ApplySettingsToUi();
        // v1.1.2 #11: apply the new BGM switch immediately (and restart BGM if it had been stopped).
        if (gameManager != null && gameManager.Sfx != null)
        {
            gameManager.Sfx.RefreshAudioNow();
        }
        PlayUiSound();
    }

    public void OnSfxToggle()
    {
        EnsureRefs();
        SettingsStore.SfxOn = !SettingsStore.SfxOn;
        ApplySettingsToUi();
        if (gameManager != null && gameManager.Sfx != null)
        {
            gameManager.Sfx.RefreshAudioNow();
        }
        PlayUiSound();
    }

    public void OnVibrationToggle()
    {
        EnsureRefs();
        SettingsStore.VibrationOn = !SettingsStore.VibrationOn;
        ApplySettingsToUi();
        VibrationHelper.Tap();
    }

    public void OnSwipeJumpToggle()
    {
        EnsureRefs();
        SettingsStore.SwipeJumpOn = !SettingsStore.SwipeJumpOn;
        ApplySettingsToUi();
        if (gameManager != null)
        {
            gameManager.RefreshUi();
        }
        PlayUiSound();
    }

    public void OnBgmSliderChanged(float value)
    {
        SettingsStore.BgmVolume = value;
    }

    public void OnSfxSliderChanged(float value)
    {
        SettingsStore.SfxVolume = value;
    }

    public void OnNicknameValueChanged(string value)
    {
        SettingsStore.Nickname = SettingsStore.Sanitize(value);
    }

    public void OnRandomNickname()
    {
        EnsureRefs();
        string adjective = RandomAdjectives[Random.Range(0, RandomAdjectives.Length)];
        string noun = RandomNouns[Random.Range(0, RandomNouns.Length)];
        int number = Random.Range(0, 10000);
        string nickname = SettingsStore.Sanitize(adjective + noun + number.ToString("0000"));
        SettingsStore.Nickname = nickname;
        SyncNicknameFieldsFromStore();
        PlayUiSound();
    }

    // ------------------------------------------------------------------ leaderboard (B plan)

    public void OnOpenLeaderboard()
    {
        EnsureRefs();
        if (settingsPanel != null)
        {
            settingsPanel.SetActive(false);
        }
        if (helpPanel != null)
        {
            helpPanel.SetActive(false);
        }
        if (leaderboardPanel != null)
        {
            leaderboardPanel.SetActive(true);
        }
        stickyStatus = null;
        SyncNicknameFieldsFromStore();
        RefreshLeaderboardHeader();
        PlayUiSound();
        StartCoroutine(FetchLeaderboardRoutine());
    }

    public void OnCloseLeaderboard()
    {
        EnsureRefs();
        if (leaderboardPanel != null)
        {
            leaderboardPanel.SetActive(false);
        }
        PlayUiSound();
    }

    public void OnLeaderboardAgain()
    {
        EnsureRefs();
        if (leaderboardPanel != null)
        {
            leaderboardPanel.SetActive(false);
        }
        if (gameManager != null)
        {
            gameManager.OnRestartPressed();
        }
    }

    public void OnSubmitScorePressed()
    {
        EnsureRefs();
        if (busy || submittedForRun)
        {
            return;
        }
        int score = 0;
        int current = 0;
        if (gameManager != null)
        {
            current = gameManager.CurrentScore;
            score = current > 0 ? current : gameManager.BestScore;
        }
        PlayUiSound();
        if (score <= 0)
        {
            SetStatus("등록할 점수가 없어요", true);
            return;
        }
        // v1.1.2 #7: when falling back to BestScore (CurrentScore <= 0) and that best score was
        // already registered (or is not better than it), never POST the same score again.
        if (current <= 0 && SettingsStore.LastScore >= score)
        {
            submittedForRun = true;
            submittedScore = SettingsStore.LastScore;
            LockSubmittedButtons();
            SetStatus("이미 등록된 최고 점수예요", true);
            SetGameOverStatus("이미 등록된 최고 점수예요");
            return;
        }
        StartCoroutine(SubmitRoutine(score));
    }

    /// <summary>Disables both score-submit buttons and switches their labels to 등록 완료.</summary>
    private void LockSubmittedButtons()
    {
        if (registerButton != null)
        {
            registerButton.interactable = false;
        }
        if (boardSubmitButton != null)
        {
            boardSubmitButton.interactable = false;
        }
        if (registerLabel != null)
        {
            registerLabel.text = "등록 완료";
        }
        if (boardSubmitLabel != null)
        {
            boardSubmitLabel.text = "등록 완료";
        }
    }

    /// <summary>Clears the per-run submission lock when a new run starts (v1.1.2 #7).</summary>
    public void ResetSubmitForNewRun()
    {
        submittedForRun = false;
        submittedScore = 0;
        EnsureRefs();
        if (registerButton != null)
        {
            registerButton.interactable = true;
        }
        if (boardSubmitButton != null)
        {
            boardSubmitButton.interactable = true;
        }
        if (registerLabel != null)
        {
            registerLabel.text = "내 점수 등록";
        }
        if (boardSubmitLabel != null)
        {
            boardSubmitLabel.text = "내 점수 등록";
        }
    }

    private IEnumerator SubmitRoutine(int score)
    {
        busy = true;
        SetStatus("점수를 등록하는 중...", true);
        yield return LeaderboardClient.Submit(SettingsStore.Nickname, score, OnSubmitSuccess, OnSubmitError);
        busy = false;
    }

    private void OnSubmitSuccess(RabbitPostResult result)
    {
        submittedForRun = true;
        submittedScore = result.entry.score;
        LockSubmittedButtons();
        SettingsStore.SaveLastEntry(result.entry.id, result.rank, result.entry.score);
        SettingsStore.Nickname = result.entry.nickname;
        SyncNicknameFieldsFromStore();
        RefreshLeaderboardHeader();
        stickyStatus = "등록 완료! " + result.rank + "위 (전체 " + result.total + "명) · " + result.entry.nickname;
        if (settingsPanel != null)
        {
            settingsPanel.SetActive(false);
        }
        if (leaderboardPanel != null)
        {
            leaderboardPanel.SetActive(true);
        }
        SetStatus(stickyStatus, true);
        SetGameOverStatus(stickyStatus);
        PlayUiSound();
        StartCoroutine(FetchLeaderboardRoutine());
    }

    private void OnSubmitError(string message)
    {
        string text = "등록하지 못했어요 · " + message;
        SetStatus(text, true);
        SetGameOverStatus(text);
    }

    private IEnumerator FetchLeaderboardRoutine()
    {
        SetStatus("실시간 순위를 불러오는 중...", true);
        yield return LeaderboardClient.FetchTop(20, OnLeaderboardLoaded, OnLeaderboardFailed);
    }

    private void OnLeaderboardLoaded(RabbitScoreList list)
    {
        lastList = list;
        FillLeaderboard(list);
        if (!string.IsNullOrEmpty(stickyStatus))
        {
            SetStatus(stickyStatus, true);
        }
        else
        {
            SetStatus("총 " + list.total + "명 기록 · 실시간 반영", true);
        }
    }

    private void OnLeaderboardFailed(string message)
    {
        SetStatus("순위를 불러오지 못했어요 · " + message, true);
        FillLeaderboard(lastList);
    }

    private void SetStatus(string text, bool visible)
    {
        if (leaderboardStatusText != null)
        {
            leaderboardStatusText.text = visible ? text : "";
        }
    }

    private void SetGameOverStatus(string text)
    {
        if (gameOverStatusText != null)
        {
            gameOverStatusText.text = string.IsNullOrEmpty(text) ? "" : text;
        }
    }

    public void ClearGameOverStatus()
    {
        SetGameOverStatus("");
    }

    private void PlayUiSound()
    {
        if (gameManager != null)
        {
            gameManager.PlayUiSound();
        }
    }

    private bool IsMyRow(RabbitScoreRow row)
    {
        if (row == null)
        {
            return false;
        }
        string myId = SettingsStore.LastEntryId;
        if (!string.IsNullOrEmpty(myId) && row.id == myId)
        {
            return true;
        }
        if (string.IsNullOrEmpty(myId) && SettingsStore.LastScore > 0)
        {
            return row.score == SettingsStore.LastScore && row.nickname == SettingsStore.Nickname;
        }
        return false;
    }

    private void RefreshLeaderboardHeader()
    {
        int best = 0;
        if (gameManager != null)
        {
            best = gameManager.BestScore;
        }
        if (myBestText != null)
        {
            myBestText.text = best.ToString("N0") + "점";
        }
        int myRank = SettingsStore.LastRank;
        bool hasEntry = SettingsStore.LastScore > 0 && myRank > 0;
        if (myRankText != null)
        {
            myRankText.text = hasEntry ? myRank + "위" : "—";
        }
    }

    private void FillLeaderboard(RabbitScoreList list)
    {
        Dictionary<int, RabbitScoreRow> byRank = new Dictionary<int, RabbitScoreRow>();
        if (list != null && list.scores != null)
        {
            for (int i = 0; i < list.scores.Length; i++)
            {
                RabbitScoreRow row = list.scores[i];
                if (row != null && row.rank > 0 && !byRank.ContainsKey(row.rank))
                {
                    byRank[row.rank] = row;
                }
            }
        }

        // Podium: 1st..3rd
        for (int i = 0; i < 3; i++)
        {
            RabbitScoreRow row;
            bool has = byRank.TryGetValue(i + 1, out row);
            if (podiumName[i] != null)
            {
                podiumName[i].text = has ? row.nickname : "아직 없음";
                podiumName[i].color = has ? new Color(0.33f, 0.24f, 0.32f, 1f) : PodiumEmptyColor;
            }
            if (podiumScore[i] != null)
            {
                podiumScore[i].text = has ? row.score.ToString("N0") + "점" : "-점";
            }
        }

        // Rows 4..20
        bool myEntryInList = false;
        int myListedRank = 0;
        for (int i = 0; i < ListRowCount; i++)
        {
            int rank = ListFirstRank + i;
            RabbitScoreRow row;
            bool has = byRank.TryGetValue(rank, out row);
            bool mine = has && IsMyRow(row);
            if (mine)
            {
                myEntryInList = true;
                myListedRank = rank;
            }
            if (rowRank != null && rowRank[i] != null)
            {
                rowRank[i].text = rank.ToString();
            }
            if (rowName != null && rowName[i] != null)
            {
                rowName[i].text = has ? row.nickname : "-";
            }
            if (rowScore != null && rowScore[i] != null)
            {
                rowScore[i].text = has ? row.score.ToString("N0") + "점" : "";
            }
            if (rowBg != null && rowBg[i] != null)
            {
                rowBg[i].color = mine ? MyRowColor : NormalRowColor;
            }
            if (rowBadge != null && rowBadge[i] != null)
            {
                rowBadge[i].SetActive(mine);
            }
        }

        // Also check the podium ranks (my entry could be in 1st..3rd).
        if (!myEntryInList)
        {
            for (int i = 0; i < 3; i++)
            {
                RabbitScoreRow row;
                if (byRank.TryGetValue(i + 1, out row) && IsMyRow(row))
                {
                    myEntryInList = true;
                    myListedRank = i + 1;
                }
            }
        }

        // My rank: prefer the live row when my entry is inside the top 20, otherwise the stored rank.
        int myRank = 0;
        int myScore = 0;
        string myName = SettingsStore.Nickname;
        if (myEntryInList)
        {
            myRank = myListedRank;
            RabbitScoreRow myRow;
            if (byRank.TryGetValue(myRank, out myRow))
            {
                myScore = myRow.score;
                myName = myRow.nickname;
            }
            if (SettingsStore.LastRank != myRank)
            {
                SettingsStore.SaveLastEntry(SettingsStore.LastEntryId, myRank, myScore > 0 ? myScore : SettingsStore.LastScore);
            }
        }
        else if (SettingsStore.LastScore > 0 && SettingsStore.LastRank > 0)
        {
            myRank = SettingsStore.LastRank;
            myScore = SettingsStore.LastScore;
        }

        if (myBestText != null)
        {
            int best = gameManager != null ? gameManager.BestScore : 0;
            myBestText.text = best.ToString("N0") + "점";
        }
        if (myRankText != null)
        {
            myRankText.text = myRank > 0 ? myRank + "위" : "—";
        }

        // Pinned own row when my rank is outside TOP 20 (same rank number as the header card).
        bool showPinned = !myEntryInList && myRank > 20;
        if (pinnedRow != null)
        {
            pinnedRow.SetActive(showPinned);
            if (showPinned)
            {
                if (pinnedRank != null)
                {
                    pinnedRank.text = myRank.ToString();
                }
                if (pinnedName != null)
                {
                    pinnedName.text = string.IsNullOrEmpty(myName) ? "나" : myName;
                }
                if (pinnedScore != null)
                {
                    pinnedScore.text = myScore.ToString("N0") + "점";
                }
            }
        }

        // v1.1.2 #4: auto-scroll so my highlighted row (rank 4..20) is visible on the first screen
        // (rank 12 used to sit below the fold with rank 11 cut off).
        if (boardScroll != null)
        {
            const float rowStep = 64f;
            const float rowBlock = 56f;
            const float viewportHeight = 470f;
            float contentHeight = ListRowCount * rowStep;
            float maxOffset = Mathf.Max(0f, contentHeight - viewportHeight);
            float offset = 0f;
            if (myListedRank >= ListFirstRank && myListedRank <= 20)
            {
                offset = Mathf.Clamp((myListedRank - ListFirstRank) * rowStep + rowBlock - viewportHeight + 10f, 0f, maxOffset);
            }
            boardScroll.verticalNormalizedPosition = maxOffset > 0f ? 1f - offset / maxOffset : 1f;
        }
    }

    // ------------------------------------------------------------------ help guide (v1.1.2 #8)

    public void OnOpenHelp()
    {
        EnsureRefs();
        if (settingsPanel != null)
        {
            settingsPanel.SetActive(false);
        }
        if (leaderboardPanel != null)
        {
            leaderboardPanel.SetActive(false);
        }
        PlayUiSound();
        ShowHelp(0);
    }

    public void OnCloseHelp()
    {
        EnsureRefs();
        if (helpPanel != null)
        {
            helpPanel.SetActive(false);
        }
        PlayUiSound();
    }

    public void OnHelpPrev()
    {
        EnsureRefs();
        if (helpCard > 0)
        {
            ShowHelp(helpCard - 1);
            PlayUiSound();
        }
    }

    public void OnHelpNext()
    {
        EnsureRefs();
        if (helpCard < HelpCardCount - 1)
        {
            ShowHelp(helpCard + 1);
            PlayUiSound();
        }
        else
        {
            OnCloseHelp();
        }
    }

    private void ShowHelp(int index)
    {
        EnsureRefs();
        helpCard = Mathf.Clamp(index, 0, HelpCardCount - 1);
        if (helpPanel != null)
        {
            helpPanel.SetActive(true);
        }
        for (int i = 0; i < HelpCardCount; i++)
        {
            if (helpIllus != null && helpIllus[i] != null)
            {
                helpIllus[i].SetActive(i == helpCard);
            }
            if (helpDots != null && helpDots[i] != null)
            {
                bool active = i == helpCard;
                helpDots[i].rectTransform.sizeDelta = active ? new Vector2(52f, 18f) : new Vector2(18f, 18f);
                helpDots[i].color = active ? new Color(1f, 0.52f, 0.68f, 1f) : new Color(0.88f, 0.80f, 0.85f, 1f);
            }
        }
        if (helpCounter != null)
        {
            helpCounter.text = (helpCard + 1) + " / " + HelpCardCount;
        }
        if (helpHeadline != null)
        {
            helpHeadline.text = HelpHeadlines[helpCard];
        }
        if (helpBody != null)
        {
            helpBody.text = HelpBodies[helpCard];
        }
        if (helpTip != null)
        {
            if (helpCard == 0)
            {
                helpTip.text = SettingsStore.SwipeJumpOn ? "지금 설정: 위로 스와이프 점프" : "지금 설정: 화면 톡 치기 점프";
            }
            else
            {
                helpTip.text = HelpTips[helpCard];
            }
        }
        if (helpPrevButton != null)
        {
            helpPrevButton.interactable = helpCard > 0;
        }
        if (helpNextLabel != null)
        {
            helpNextLabel.text = helpCard == HelpCardCount - 1 ? "시작하기" : "다음";
        }
    }

    public void EditorCaptureShowHelp(int index)
    {
        EnsureRefs();
        if (settingsPanel != null)
        {
            settingsPanel.SetActive(false);
        }
        if (leaderboardPanel != null)
        {
            leaderboardPanel.SetActive(false);
        }
        ShowHelp(index);
    }

    // ------------------------------------------------------------------ editor capture helpers

    /// <summary>Edit-mode screenshot helper: shows the settings popup with demo values
    /// (BGM on, SFX off so the disabled/greyed SFX slider is visible, jump = swipe up).</summary>
    public void EditorCaptureShowSettings()
    {
        EnsureRefs();
        if (leaderboardPanel != null)
        {
            leaderboardPanel.SetActive(false);
        }
        if (settingsPanel != null)
        {
            settingsPanel.SetActive(true);
        }
        ApplyToggle(bgmToggle, true);
        ApplyToggle(sfxToggle, false);
        ApplyToggle(vibrationToggle, true);
        ApplyToggle(swipeJumpToggle, true);
        if (bgmSlider != null)
        {
            bgmSlider.SetValueWithoutNotify(0.72f);
        }
        if (sfxSlider != null)
        {
            sfxSlider.SetValueWithoutNotify(0.66f);
        }
        UpdateSliderEnabledVisual(true, bgmSlider, bgmFill, bgmHandle);
        UpdateSliderEnabledVisual(false, sfxSlider, sfxFill, sfxHandle);
        string demoNick = "명랑한당근이0520";
        if (settingsNicknameInput != null)
        {
            settingsNicknameInput.text = demoNick;
        }
        if (boardNicknameInput != null)
        {
            boardNicknameInput.text = demoNick;
        }
        if (leaderboardStatusText != null)
        {
            leaderboardStatusText.text = "";
        }
    }

    /// <summary>Edit-mode screenshot helper: shows the B-plan leaderboard filled with the
    /// confirmed mockup sample data (no network in edit mode).</summary>
    public void EditorCaptureShowLeaderboard()
    {
        EnsureRefs();
        if (settingsPanel != null)
        {
            settingsPanel.SetActive(false);
        }
        if (leaderboardPanel != null)
        {
            leaderboardPanel.SetActive(true);
        }

        string[] names = new string[]
        {
            "토깽이대장", "당근사냥꾼", "벚꽃질주", "당근도둑", "민트토끼",
            "무지개발자국", "폴짝폴짝", "벚꽃비", "행복한토끼", "구름위산책",
            "딸기우유", "명랑한당근이0520", "폴짝이는토깽", "토끼공주", "당근밭지기",
            "노란토끼", "하늘토끼", "별빛토끼", "복숭아토끼", "송이토끼"
        };
        int[] scores = new int[]
        {
            12480, 9870, 8450, 7920, 7310, 6880, 6240, 5970, 5410, 4860,
            4220, 1280, 980, 760, 640, 520, 430, 380, 310, 250
        };

        RabbitScoreList demo = new RabbitScoreList();
        demo.ok = true;
        demo.total = 34;
        demo.updatedAt = 0;
        demo.scores = new RabbitScoreRow[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            RabbitScoreRow row = new RabbitScoreRow();
            row.rank = i + 1;
            row.id = i == 11 ? "rr_demo_me" : "rr_demo_" + i;
            row.nickname = names[i];
            row.score = scores[i];
            row.createdAt = 0;
            demo.scores[i] = row;
        }
        SettingsStore.SaveLastEntry("rr_demo_me", 12, 1280);
        if (settingsNicknameInput != null)
        {
            settingsNicknameInput.text = "명랑한당근이0520";
        }
        if (boardNicknameInput != null)
        {
            boardNicknameInput.text = "명랑한당근이0520";
        }
        FillLeaderboard(demo);
        SetStatus("총 34명 기록 · 실시간 반영", true);
    }

    public void EditorCaptureHideOverlays()
    {
        EnsureRefs();
        if (settingsPanel != null)
        {
            settingsPanel.SetActive(false);
        }
        if (leaderboardPanel != null)
        {
            leaderboardPanel.SetActive(false);
        }
        if (helpPanel != null)
        {
            helpPanel.SetActive(false);
        }
        if (leaderboardStatusText != null)
        {
            leaderboardStatusText.text = "";
        }
    }
}
