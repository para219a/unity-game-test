using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

// JSON DTOs matching jini-talk Worker v1.0.50 /api/rabbit-run/scores
// (docs/rabbit-run-api.md). JsonUtility ignores unknown fields.
[Serializable]
public class RabbitScoreEntry
{
    public string id;
    public string nickname;
    public int score;
    public long createdAt;
}

[Serializable]
public class RabbitScoreRequest
{
    public string nickname;
    public int score;
}

[Serializable]
public class RabbitPostResult
{
    public bool ok;
    public RabbitScoreEntry entry;
    public int rank;
    public int total;
}

[Serializable]
public class RabbitScoreRow
{
    public int rank;
    public string id;
    public string nickname;
    public int score;
    public long createdAt;
}

[Serializable]
public class RabbitScoreList
{
    public bool ok;
    public long updatedAt;
    public int total;
    public RabbitScoreRow[] scores;
}

/// <summary>
/// Real-time rabbit runner leaderboard client (jini-talk Worker v1.0.50, seq 645 / 841):
///  POST https://jini-talk.jinisoft.workers.dev/api/rabbit-run/scores  {"nickname":"...","score":1234}
///  GET  https://jini-talk.jinisoft.workers.dev/api/rabbit-run/scores?limit=20
/// All failures are reported through the onError callback (never throws to the game loop).
/// </summary>
public static class LeaderboardClient
{
    public const string BaseUrl = "https://jini-talk.jinisoft.workers.dev/api/rabbit-run/scores";
    public const int MaxScore = 999999999;

    public static IEnumerator Submit(string nickname, int score, Action<RabbitPostResult> onSuccess, Action<string> onError)
    {
        int safeScore = Mathf.Clamp(score, 0, MaxScore);
        RabbitScoreRequest body = new RabbitScoreRequest();
        body.nickname = string.IsNullOrEmpty(nickname) ? "" : SettingsStore.Sanitize(nickname);
        body.score = safeScore;
        string json = JsonUtility.ToJson(body);
        byte[] payload = System.Text.Encoding.UTF8.GetBytes(json);

        using (UnityWebRequest req = new UnityWebRequest(BaseUrl, "POST"))
        {
            req.uploadHandler = new UploadHandlerRaw(payload);
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Content-Type", "application/json");
            req.timeout = 12;
            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)
            {
                if (onError != null)
                {
                    onError(DescribeError(req));
                }
                yield break;
            }

            RabbitPostResult result = null;
            try
            {
                result = JsonUtility.FromJson<RabbitPostResult>(req.downloadHandler.text);
            }
            catch (Exception)
            {
                result = null;
            }
            if (result == null || !result.ok || result.entry == null)
            {
                if (onError != null)
                {
                    onError("응답을 해석하지 못했어요");
                }
                yield break;
            }
            if (onSuccess != null)
            {
                onSuccess(result);
            }
        }
    }

    public static IEnumerator FetchTop(int limit, Action<RabbitScoreList> onSuccess, Action<string> onError)
    {
        string url = BaseUrl + "?limit=" + Mathf.Clamp(limit, 1, 100);
        using (UnityWebRequest req = UnityWebRequest.Get(url))
        {
            req.downloadHandler = new DownloadHandlerBuffer();
            req.SetRequestHeader("Accept", "application/json");
            req.timeout = 12;
            yield return req.SendWebRequest();

            if (req.result != UnityWebRequest.Result.Success)
            {
                if (onError != null)
                {
                    onError(DescribeError(req));
                }
                yield break;
            }

            RabbitScoreList list = null;
            try
            {
                list = JsonUtility.FromJson<RabbitScoreList>(req.downloadHandler.text);
            }
            catch (Exception)
            {
                list = null;
            }
            if (list == null || !list.ok)
            {
                if (onError != null)
                {
                    onError("응답을 해석하지 못했어요");
                }
                yield break;
            }
            if (list.scores == null)
            {
                list.scores = new RabbitScoreRow[0];
            }
            if (onSuccess != null)
            {
                onSuccess(list);
            }
        }
    }

    private static string DescribeError(UnityWebRequest req)
    {
        long code = req.responseCode;
        if (code == 429)
        {
            return "요청이 너무 많아요. 잠시 후 다시 시도해 주세요";
        }
        if (code == 400)
        {
            return "점수 형식이 올바르지 않아요";
        }
        if (code == 413)
        {
            return "요청이 너무 커요";
        }
        if (code >= 500)
        {
            return "서버 오류 (" + code + ")";
        }
        if (code == 0)
        {
            return "네트워크에 연결할 수 없어요";
        }
        return "오류 (" + code + ")";
    }
}
