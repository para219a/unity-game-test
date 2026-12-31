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
        PlayUiSound();
    }

    public void OnSfxToggle()
    {
        EnsureRefs();
        SettingsStore.SfxOn = !SettingsStore.SfxOn;
        ApplySettingsToUi();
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
        if (busy)
        {
            return;
        }
        int score = 0;
        if (gameManager != null)
        {
            score = gameManager.CurrentScore > 0 ? gameManager.CurrentScore : gameManager.BestScore;
        }
        PlayUiSound();
        StartCoroutine(SubmitRoutine(score));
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
        if (leaderboardStatusText != null)
        {
            leaderboardStatusText.text = "";
        }
    }
}
