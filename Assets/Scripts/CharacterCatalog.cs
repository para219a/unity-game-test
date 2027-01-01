/// <summary>
/// The 10 playable characters of Plumberry Plains Vol. 2 (ChibiPup, free pack) selectable on the
/// v1.1.3 character board. Runtime-safe: no Unity asset references, only ids and copy.
/// The model folder name on disk is the pack's export name (id → folder, e.g. kiki → kiki-the-rabbit).
/// </summary>
public static class CharacterCatalog
{
    public sealed class Entry
    {
        public readonly string id;
        public readonly string folder;
        public readonly string displayName;
        public readonly string species;
        public readonly string tagline;
        public readonly string flavor;
        public readonly bool isDefault;

        public Entry(string id, string folder, string displayName, string species, string tagline, string flavor, bool isDefault)
        {
            this.id = id;
            this.folder = folder;
            this.displayName = displayName;
            this.species = species;
            this.tagline = tagline;
            this.flavor = flavor;
            this.isDefault = isDefault;
        }
    }

    public const string DefaultId = "kiki";
    public const int Count = 10;

    public static readonly Entry[] All = new Entry[]
    {
        new Entry("kiki", "kiki-the-rabbit", "키키", "토끼", "용감하고 장난기 많은 토끼", "가방엔 당근 간식이 가득!", true),
        new Entry("bruno", "bruno-the-bear", "브루노", "곰", "듬직하고 마음 따뜻한 곰", "머스터드 목도리가 포인트", false),
        new Entry("ernie", "ernie-the-duck", "어니", "오리", "노래를 좋아하는 명랑한 오리", "보라 조끼를 입은 노란 오리", false),
        new Entry("freya", "freya-the-hamster", "프레야", "햄스터", "호기심 많은 볼주머니 햄스터", "초록 목도리에 볼주머니가 빵빵", false),
        new Entry("homer", "homer-the-wolf", "호머", "늑대", "겉은 시크하지만 다정한 늑대", "주황 나비넥타이를 멋지게", false),
        new Entry("ollie", "ollie-the-songbird", "올리", "노래새", "아침을 깨우는 노래새", "노란 스웨터를 입은 파랑새", false),
        new Entry("orson", "orson-the-penguin", "오슨", "펭귄", "뒤뚱뒤뚱 씩씩한 펭귄", "작은 방울 목걸이가 포인트", false),
        new Entry("pip", "pip-the-bird", "핍", "새", "가방 메고 여행 다니는 아기새", "가방 멘 여행 좋아하는 아기새", false),
        new Entry("poppy", "poppy-the-mouse", "포피", "생쥐", "작고 소중한 수다쟁이 생쥐", "커다란 귀에 노란 목도리", false),
        new Entry("zinnia", "zinnia-the-fox", "지니아", "여우", "영리하고 당찬 회색 여우", "분홍 스웨터 입은 멋쟁이 여우", false)
    };

    /// <summary>Index of the character id (case-insensitive); -1 when unknown/empty.</summary>
    public static int IndexOf(string id)
    {
        if (string.IsNullOrEmpty(id))
        {
            return -1;
        }
        for (int i = 0; i < All.Length; i++)
        {
            if (string.Equals(All[i].id, id, System.StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }
        return -1;
    }

    public static bool IsValid(string id)
    {
        return IndexOf(id) >= 0;
    }

    /// <summary>Entry for the id; falls back to the default (Kiki) when unknown.</summary>
    public static Entry Get(string id)
    {
        int index = IndexOf(id);
        return index >= 0 ? All[index] : All[0];
    }

    /// <summary>Canonical id; unknown or empty values become "kiki".</summary>
    public static string Normalize(string id)
    {
        int index = IndexOf(id);
        return index >= 0 ? All[index].id : DefaultId;
    }

    /// <summary>Model folder name under Assets/Models/Characters (e.g. "kiki" → "kiki-the-rabbit").</summary>
    public static string FolderOf(string id)
    {
        int index = IndexOf(id);
        return index >= 0 ? All[index].folder : All[0].folder;
    }

    /// <summary>Catalog index for the id; unknown values fall back to the default character (0).</summary>
    public static int IndexOrZero(string id)
    {
        int index = IndexOf(id);
        return index >= 0 ? index : 0;
    }
}
