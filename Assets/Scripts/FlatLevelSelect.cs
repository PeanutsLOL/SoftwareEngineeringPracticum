using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Four-entry difficulty picker in the issue #5 flat medieval garrison style.
/// Each tier is a stone tablet/placard with its own heraldic emblem: horn for Easy,
/// battle standard for Normal, skull banner for Hard and watchtower for Endless.
/// Easy is always open, Normal opens after an Easy clear, Hard after Normal,
/// and Endless opens after a Hard clear. Choosing an unlocked card starts SampleScene.
/// </summary>
public class FlatLevelSelect : MonoBehaviour
{
    private Canvas canvas;
    private RectTransform cardsRoot;
    private DefenseContent content;

    private void Awake()
    {
        GameSettings.Load();
        FlatUi.EnsureEventSystem();
        content = Resources.Load<DefenseContent>("HeroDefenseContent");

        canvas = FlatUi.CreateCanvas("FlatLevelSelectCanvas", 10);
        canvas.transform.SetParent(transform, false);

        RectTransform root = FlatUi.Stretch("Root", canvas.transform);
        FlatUi.CreateBackdrop(root, "GreenBackground");

        Image board = FlatUi.CreateFramedSurface(root, "Frame", new Vector2(0f, -5f), new Vector2(1720f, 950f),
            FlatUi.ForestPanel, FlatUi.BronzeLine, true, false);
        FlatUi.CreateIcon(board.transform, "Crest", "battle_flag", new Vector2(0f, 424f), new Vector2(84f, 84f));
        FlatUi.CreateText(board.transform, "Title", "选择难度", 82, FlatUi.Ink,
            TextAnchor.MiddleCenter, new Vector2(0f, 334f), new Vector2(1000f, 90f));
        FlatUi.CreateOrnament(board.transform, "TitleRule", new Vector2(0f, 270f), 380f, 28f, FlatUi.Gold);

        cardsRoot = FlatUi.CreateRect("Cards", board.transform);
        FlatUi.StretchFull(cardsRoot);
        RebuildCards();

        FlatUi.CreateButton(board.transform, "BackButton", "返回", new Vector2(-700f, -424f), new Vector2(260f, 72f), 34,
            FlatButtonStyle.Secondary, () => SceneManager.LoadScene("MainMenu"));
    }

    private void Update()
    {
        if (Input.GetKeyDown(KeyCode.Escape))
            SceneManager.LoadScene("MainMenu");
    }

    private void RebuildCards()
    {
        for (int i = cardsRoot.childCount - 1; i >= 0; i--)
            Destroy(cardsRoot.GetChild(i).gameObject);

        for (int i = 0; i < 4; i++)
            BuildCard((DifficultyTier)i, -600f + i * 400f, -28f);
    }

    private void BuildCard(DifficultyTier tier, float x, float y)
    {
        bool unlocked = CampaignProgress.IsUnlocked(tier);
        bool selected = unlocked && CampaignProgress.SelectedDifficulty == tier;
        DifficultyDefinition difficulty = content != null ? content.GetDifficulty(tier) : null;

        string name = difficulty != null ? difficulty.displayName : DefaultName(tier);
        int leakLimit = difficulty != null ? difficulty.leakLimit : DefaultLeakLimit(tier);

        Color cardColor = selected ? Color.white : unlocked ? FlatUi.ForestRaised : FlatUi.ForestSlot;
        Color lockedInk = FlatUi.Hex("B3A78D");
        Color lockedSoft = FlatUi.Hex("968B75");
        Color mainInk = !unlocked ? lockedInk : selected ? FlatUi.DarkInk : FlatUi.Ink;
        Color softInk = !unlocked ? lockedSoft : selected ? FlatUi.DarkSoft : FlatUi.InkSoft;
        Color mutedInk = !unlocked ? lockedSoft : selected ? FlatUi.DarkSoft : FlatUi.InkMuted;
        Color leakInk = !unlocked ? lockedSoft : selected ? FlatUi.Hex("6A4823") : FlatUi.GoldBright;
        Color frameColor = selected ? FlatUi.GoldBright
            : unlocked ? new Color(FlatUi.Copper.r, FlatUi.Copper.g, FlatUi.Copper.b, 0.92f)
            : new Color(FlatUi.BronzeLine.r, FlatUi.BronzeLine.g, FlatUi.BronzeLine.b, 0.45f);

        Image card = FlatUi.CreateSurface(cardsRoot, "DifficultyCard" + (int)tier, new Vector2(x, y), new Vector2(380f, 440f), cardColor);
        if (selected && FlatUi.ParchmentSprite != null)
            card.sprite = FlatUi.ParchmentSprite;
        if (card.sprite == null)
            card.sprite = FlatUi.RoundedSprite;
        card.type = Image.Type.Sliced;
        FlatUi.AddFrame(card.rectTransform, frameColor, selected);

        Button button = card.gameObject.AddComponent<Button>();
        button.targetGraphic = card;
        button.transition = Selectable.Transition.ColorTint;
        ColorBlock colors = ColorBlock.defaultColorBlock;
        colors.normalColor = Color.white;
        colors.highlightedColor = selected ? new Color(1.03f, 1.01f, 0.96f, 1f)
            : unlocked ? new Color(1.10f, 1.06f, 0.98f, 1f) : Color.white;
        colors.pressedColor = selected ? new Color(0.93f, 0.90f, 0.83f, 1f)
            : unlocked ? new Color(0.85f, 0.85f, 0.80f, 1f) : Color.white;
        colors.selectedColor = Color.white;
        colors.disabledColor = Color.white; // Locked cards carry their own quieter palette.
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.08f;
        button.colors = colors;
        button.interactable = unlocked;
        button.onClick.AddListener(() => ChooseDifficulty(tier));
        if (unlocked)
            card.gameObject.AddComponent<UiSoundTrigger>();

        Color badgeFrame = !unlocked ? new Color(FlatUi.BronzeLine.r, FlatUi.BronzeLine.g, FlatUi.BronzeLine.b, 0.4f)
            : selected ? FlatUi.GoldBright : FlatUi.Copper;
        Image badge = FlatUi.CreateFramedSurface(card.transform, "TierBadge", new Vector2(0f, 162f), new Vector2(96f, 96f),
            FlatUi.ForestDeep, badgeFrame, false, false);
        FlatUi.CreateIcon(badge.transform, "TierIcon", TierIcon(tier), Vector2.zero, new Vector2(86f, 86f),
            unlocked ? Color.white : new Color(0.62f, 0.65f, 0.60f, 0.55f));

        FlatUi.CreateText(card.transform, "TierLabel", "难度 · " + TierRoman(tier), 24, mutedInk,
            TextAnchor.MiddleCenter, new Vector2(0f, 96f), new Vector2(320f, 32f));
        FlatUi.CreateText(card.transform, "DifficultyName", name, 58, mainInk,
            TextAnchor.MiddleCenter, new Vector2(0f, 42f), new Vector2(340f, 68f));

        Image rule = FlatUi.CreateImage(card.transform, "Rule", selected ? new Color(0.10f, 0.13f, 0.09f, 0.24f) : new Color(1f, 1f, 1f, 0.15f), false, false);
        FlatUi.PlaceCenter(rule.rectTransform, new Vector2(0f, -2f), new Vector2(292f, 2f));

        FlatUi.CreateText(card.transform, "LeakLimit", "漏怪上限：" + leakLimit + " 只", 25, leakInk,
            TextAnchor.MiddleCenter, new Vector2(0f, -46f), new Vector2(340f, 38f));

        string note = !unlocked
            ? (tier == DifficultyTier.Normal ? "通关简单后解锁"
                : tier == DifficultyTier.Hard ? "通关正常后解锁" : "通关困难后解锁")
            : "点击此卡立即开战";
        FlatUi.CreateText(card.transform, "Note", note, 22, mutedInk,
            TextAnchor.MiddleCenter, new Vector2(0f, -88f), new Vector2(340f, 34f));
        if (tier == DifficultyTier.Endless)
        {
            int best = CampaignProgress.BestEndlessWave;
            FlatUi.CreateText(card.transform, "BestWave",
                best > 0 ? "最佳纪录：第 " + best + " 波" : "尚未留下纪录", 20, mutedInk,
                TextAnchor.MiddleCenter, new Vector2(0f, -119f), new Vector2(340f, 28f));
        }

        Image status = FlatUi.CreateFramedSurface(card.transform, "Status", new Vector2(0f, -170f), new Vector2(252f, 48f),
            selected ? FlatUi.ForestDeep : unlocked ? FlatUi.ForestSlot : new Color(0.055f, 0.12f, 0.085f, 0.9f),
            selected ? FlatUi.Gold : unlocked ? FlatUi.BronzeLine : new Color(FlatUi.BronzeLine.r, FlatUi.BronzeLine.g, FlatUi.BronzeLine.b, 0.4f),
            false, false);
        string statusLabel = !unlocked ? "未解锁" : selected ? "当前选择" : "可挑战";
        FlatUi.CreateText(status.transform, "StatusText", statusLabel, 24,
            !unlocked ? lockedSoft : selected ? FlatUi.GoldBright : FlatUi.InkSoft,
            TextAnchor.MiddleCenter, Vector2.zero, new Vector2(238f, 42f));
    }

    private static string TierIcon(DifficultyTier tier)
    {
        if (tier == DifficultyTier.Normal) return "battle_flag";
        if (tier == DifficultyTier.Hard) return "skull_banner";
        if (tier == DifficultyTier.Endless) return "watchtower";
        return "war_horn";
    }

    private void ChooseDifficulty(DifficultyTier tier)
    {
        if (!CampaignProgress.IsUnlocked(tier))
            return;
        CampaignProgress.SelectedDifficulty = tier;
        SceneManager.LoadScene("SampleScene");
    }

    private static string TierRoman(DifficultyTier tier)
    {
        if (tier == DifficultyTier.Normal) return "II";
        if (tier == DifficultyTier.Hard) return "III";
        if (tier == DifficultyTier.Endless) return "∞";
        return "I";
    }

    private static string DefaultName(DifficultyTier tier)
    {
        return tier == DifficultyTier.Normal ? "正常" : tier == DifficultyTier.Hard ? "困难" : "简单";
    }

    private static int DefaultLeakLimit(DifficultyTier tier)
    {
        return tier == DifficultyTier.Hard ? 1 : tier == DifficultyTier.Normal ? 3 : 5;
    }

    private void OnDestroy()
    {
        if (canvas != null)
            Destroy(canvas.gameObject);
    }
}
