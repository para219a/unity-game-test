using System.Text;
using UnityEngine;

/// <summary>
/// Player settings persisted with PlayerPrefs (seq 645 + seq 841):
///  - BGM on/off + volume, SFX on/off + volume (independent)
///  - Vibration on/off
///  - Jump mode: swipe up (ON) or tap screen (OFF)
///  - Nickname (max 16 chars, empty = server-generated random nickname on submit)
///  - Last submitted leaderboard entry (id / rank / score) for the "my rank" row.
/// </summary>
public static class SettingsStore
{
    private const string KeyBgmOn = "KIKI_BGM_ON";
    private const string KeyBgmVolume = "KIKI_BGM_VOLUME";
    private const string KeySfxOn = "KIKI_SFX_ON";
    private const string KeySfxVolume = "KIKI_SFX_VOLUME";
    private const string KeyVibrationOn = "KIKI_VIBRATION_ON";
    private const string KeySwipeJumpOn = "KIKI_SWIPE_JUMP";
    private const string KeyNickname = "KIKI_NICKNAME";
    private const string KeyEntryId = "KIKI_LAST_ENTRY_ID";
    private const string KeyLastRank = "KIKI_LAST_RANK";
    private const string KeyLastScore = "KIKI_LAST_SCORE";
    private const string KeyHelpSeen = "KIKI_HELP_SEEN";
    private const string KeyCharacter = "KIKI_CHARACTER"; // "" = not chosen yet (first run, v1.1.3)

    public const int NicknameMaxLength = 16;

    /// <summary>True once the player picked one of the 10 Plumberry characters (v1.1.3).</summary>
    public static bool HasChosenCharacter
    {
        get { return !string.IsNullOrEmpty(PlayerPrefs.GetString(KeyCharacter, "")); }
    }

    /// <summary>Chosen character id ("kiki" … "zinnia"); unknown/empty values normalize to "kiki".</summary>
    public static string SelectedCharacter
    {
        get { return CharacterCatalog.Normalize(PlayerPrefs.GetString(KeyCharacter, "")); }
        set
        {
            PlayerPrefs.SetString(KeyCharacter, CharacterCatalog.Normalize(value));
            PlayerPrefs.Save();
        }
    }

    /// <summary>True once the first-run help card has been shown (v1.1.2 #8).</summary>
    public static bool HelpSeen
    {
        get { return PlayerPrefs.GetInt(KeyHelpSeen, 0) != 0; }
        set { PlayerPrefs.SetInt(KeyHelpSeen, value ? 1 : 0); PlayerPrefs.Save(); }
    }

    public static bool BgmOn
    {
        get { return PlayerPrefs.GetInt(KeyBgmOn, 1) != 0; }
        set { PlayerPrefs.SetInt(KeyBgmOn, value ? 1 : 0); PlayerPrefs.Save(); }
    }

    public static float BgmVolume
    {
        get { return Mathf.Clamp01(PlayerPrefs.GetFloat(KeyBgmVolume, 0.72f)); }
        // No Save() per slider drag tick — PlayerPrefs flushes on pause/quit.
        set { PlayerPrefs.SetFloat(KeyBgmVolume, Mathf.Clamp01(value)); }
    }

    public static bool SfxOn
    {
        get { return PlayerPrefs.GetInt(KeySfxOn, 1) != 0; }
        set { PlayerPrefs.SetInt(KeySfxOn, value ? 1 : 0); PlayerPrefs.Save(); }
    }

    public static float SfxVolume
    {
        get { return Mathf.Clamp01(PlayerPrefs.GetFloat(KeySfxVolume, 0.80f)); }
        set { PlayerPrefs.SetFloat(KeySfxVolume, Mathf.Clamp01(value)); }
    }

    public static bool VibrationOn
    {
        get { return PlayerPrefs.GetInt(KeyVibrationOn, 1) != 0; }
        set { PlayerPrefs.SetInt(KeyVibrationOn, value ? 1 : 0); PlayerPrefs.Save(); }
    }

    /// <summary>ON = swipe up to jump, OFF = tap the screen to jump.</summary>
    public static bool SwipeJumpOn
    {
        get { return PlayerPrefs.GetInt(KeySwipeJumpOn, 1) != 0; }
        set { PlayerPrefs.SetInt(KeySwipeJumpOn, value ? 1 : 0); PlayerPrefs.Save(); }
    }

    public static string Nickname
    {
        get { return PlayerPrefs.GetString(KeyNickname, ""); }
        set { PlayerPrefs.SetString(KeyNickname, Sanitize(value)); PlayerPrefs.Save(); }
    }

    public static string LastEntryId
    {
        get { return PlayerPrefs.GetString(KeyEntryId, ""); }
    }

    public static int LastRank
    {
        get { return PlayerPrefs.GetInt(KeyLastRank, 0); }
    }

    public static int LastScore
    {
        get { return PlayerPrefs.GetInt(KeyLastScore, 0); }
    }

    public static void SaveLastEntry(string entryId, int rank, int score)
    {
        PlayerPrefs.SetString(KeyEntryId, string.IsNullOrEmpty(entryId) ? "" : entryId);
        PlayerPrefs.SetInt(KeyLastRank, Mathf.Max(0, rank));
        PlayerPrefs.SetInt(KeyLastScore, Mathf.Max(0, score));
        PlayerPrefs.Save();
    }

    /// <summary>Trims, removes control characters and truncates to 16 characters.</summary>
    public static string Sanitize(string raw)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return "";
        }
        string trimmed = raw.Trim();
        StringBuilder builder = new StringBuilder(NicknameMaxLength);
        for (int i = 0; i < trimmed.Length && builder.Length < NicknameMaxLength; i++)
        {
            char c = trimmed[i];
            if (c < 0x20 || c == 0x7F || (c >= 0x80 && c <= 0x9F) || c == 0x200B || c == 0x200C || c == 0x200D || c == 0xFEFF)
            {
                continue;
            }
            builder.Append(c);
        }
        return builder.ToString();
    }
}
