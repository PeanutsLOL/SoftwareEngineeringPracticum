using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Runtime-built main menu in the reference's flat green / grey language.
/// The shop is gone: the primary action opens the difficulty picker, and the
/// other two buttons stay inside the same flat modal canvas.
/// </summary>
public class FlatMainMenu : MonoBehaviour
{
    private Canvas canvas;
    private RectTransform modalRoot;
    private CanvasGroup canvasGroup;
    private string currentPage = string.Empty;
    private string codexTab = "heroes";
    private float fade;
    private Text footerLeft;
    private Text footerRight;
    private DefenseContent content;

    private void Awake()
    {
        GameSettings.Load();
        FlatUi.EnsureEventSystem();
        content = Resources.Load<DefenseContent>("HeroDefenseContent");

        canvas = FlatUi.CreateCanvas("FlatMainMenuCanvas", 10);
        canvas.transform.SetParent(transform, false);
        canvasGroup = canvas.gameObject.AddComponent<CanvasGroup>();
        canvasGroup.alpha = 0f;

        RectTransform root = FlatUi.Stretch("Root", canvas.transform);
        Image background = FlatUi.CreateImage(root, "GreenBackground", FlatUi.Green, false, true);
        FlatUi.StretchFull(background.rectTransform);

        Image frame = FlatUi.CreateImage(root, "Frame", new Color(1f, 1f, 1f, 0.07f), true, false);
        FlatUi.PlaceCenter(frame.rectTransform, new Vector2(0f, -15f), new Vector2(1690f, 930f));

        Text title = FlatUi.CreateText(root, "Title", "中世纪塔防", 150, FlatUi.Ink,
            TextAnchor.MiddleCenter, new Vector2(0f, 305f), new Vector2(1500f, 230f));
        title.fontStyle = FontStyle.Normal;

        FlatUi.CreateText(root, "Subtitle", "六位英雄 · 十二波敌潮 · 守住王城", 29, FlatUi.InkSoft,
            TextAnchor.MiddleCenter, new Vector2(0f, 180f), new Vector2(1100f, 50f));

        FlatUi.CreateButton(root, "StartButton", "开始游戏", new Vector2(0f, 45f), new Vector2(620f, 164f), 68,
            FlatButtonStyle.Primary, OnStartClicked);
        FlatUi.CreateButton(root, "SettingsButton", "设置", new Vector2(-172f, -145f), new Vector2(310f, 136f), 48,
            FlatButtonStyle.Secondary, () => OpenModal("settings"));
        FlatUi.CreateButton(root, "CodexButton", "图鉴", new Vector2(172f, -145f), new Vector2(310f, 136f), 48,
            FlatButtonStyle.Secondary, () => OpenModal("codex"));

        footerLeft = FlatUi.CreateText(root, "FooterLeft", "部署英雄 · 布置防线 · 撑过敌潮", 24, FlatUi.InkMuted,
            TextAnchor.MiddleLeft, new Vector2(-425f, -415f), new Vector2(760f, 44f));
        footerRight = FlatUi.CreateText(root, "FooterRight", "简单 · 正常 · 困难", 24, FlatUi.InkMuted,
            TextAnchor.MiddleRight, new Vector2(425f, -415f), new Vector2(760f, 44f));

        modalRoot = FlatUi.Stretch("ModalRoot", canvas.transform);
        modalRoot.gameObject.SetActive(false);
    }

    private void Update()
    {
        if (fade < 1f)
        {
            fade = Mathf.MoveTowards(fade, 1f, Time.unscaledDeltaTime * 4.5f);
            if (canvasGroup != null)
                canvasGroup.alpha = fade;
        }

        if (modalRoot != null && modalRoot.gameObject.activeSelf && Input.GetKeyDown(KeyCode.Escape))
            CloseModal();
    }

    private void OnStartClicked()
    {
        SceneManager.LoadScene("LevelSelect");
    }

    private void CloseModal()
    {
        if (modalRoot == null)
            return;
        modalRoot.gameObject.SetActive(false);
        footerLeft.gameObject.SetActive(true);
        footerRight.gameObject.SetActive(true);
        currentPage = string.Empty;
        PlayerPrefs.Save();
    }

    private void OpenModal(string page)
    {
        currentPage = page;
        modalRoot.gameObject.SetActive(true);
        footerLeft.gameObject.SetActive(false);
        footerRight.gameObject.SetActive(false);
        RebuildModal();
    }

    private void RebuildModal()
    {
        for (int i = modalRoot.childCount - 1; i >= 0; i--)
            Destroy(modalRoot.GetChild(i).gameObject);

        FlatUi.CreateFullDim(modalRoot, "Dim", new Color(0.055f, 0.09f, 0.07f, 0.78f));
        Image panel = FlatUi.CreateSurface(modalRoot, "Panel", Vector2.zero, new Vector2(1460f, 880f), FlatUi.GreenDeep);

        if (currentPage == "settings")
            BuildSettings(panel.transform);
        else
            BuildCodex(panel.transform);
    }

    private void BuildModalHeader(Transform panel, string titleText, string subtitleText)
    {
        FlatUi.CreateText(panel, "ModalTitle", titleText, 64, FlatUi.Ink,
            TextAnchor.MiddleLeft, new Vector2(-280f, 342f), new Vector2(680f, 90f));
        FlatUi.CreateText(panel, "ModalSubtitle", subtitleText, 26, FlatUi.InkSoft,
            TextAnchor.MiddleLeft, new Vector2(-120f, 276f), new Vector2(1000f, 44f));
        FlatUi.CreateButton(panel, "CloseButton", "关闭", new Vector2(580f, -384f), new Vector2(210f, 58f), 30,
            FlatButtonStyle.Secondary, CloseModal);
    }

    private void BuildSettings(Transform panel)
    {
        BuildModalHeader(panel, "设置", "调整到最适合你的操作手感。设置会自动保存。");

        Image card = FlatUi.CreateSurface(panel, "SettingsCard", new Vector2(0f, -18f), new Vector2(1080f, 420f), FlatUi.GreenDock);

        FlatUi.CreateText(card.transform, "VolumeTitle", "主音量", 40, FlatUi.Ink,
            TextAnchor.MiddleLeft, new Vector2(-240f, 125f), new Vector2(420f, 62f));
        Text volumeValue = FlatUi.CreateText(card.transform, "VolumeValue", Mathf.RoundToInt(GameSettings.MasterVolume * 100f) + "%", 32, FlatUi.InkSoft,
            TextAnchor.MiddleRight, new Vector2(380f, 125f), new Vector2(160f, 56f));
        FlatUi.CreateSlider(card.transform, "VolumeSlider", new Vector2(0f, 70f), new Vector2(900f, 58f), 0f, 1f, GameSettings.MasterVolume,
            value =>
            {
                GameSettings.MasterVolume = value;
                if (volumeValue != null)
                    volumeValue.text = Mathf.RoundToInt(value * 100f) + "%";
            });

        FlatUi.CreateText(card.transform, "SensitivityTitle", "视角灵敏度", 40, FlatUi.Ink,
            TextAnchor.MiddleLeft, new Vector2(-240f, -12f), new Vector2(420f, 62f));
        Text sensitivityValue = FlatUi.CreateText(card.transform, "SensitivityValue", GameSettings.CameraSensitivity.ToString("0.00") + "×", 32, FlatUi.InkSoft,
            TextAnchor.MiddleRight, new Vector2(380f, -12f), new Vector2(160f, 56f));
        FlatUi.CreateSlider(card.transform, "SensitivitySlider", new Vector2(0f, -68f), new Vector2(900f, 58f), 0.35f, 2f, GameSettings.CameraSensitivity,
            value =>
            {
                GameSettings.CameraSensitivity = value;
                if (sensitivityValue != null)
                    sensitivityValue.text = value.ToString("0.00") + "×";
            });

        FlatUi.CreateButton(card.transform, "DefaultsButton", "恢复默认", new Vector2(-190f, -166f), new Vector2(260f, 60f), 30,
            FlatButtonStyle.Secondary, () =>
            {
                GameSettings.MasterVolume = 0.8f;
                GameSettings.CameraSensitivity = 1f;
                RebuildModal();
            });
        FlatUi.CreateText(card.transform, "SettingsNote", "鼠标滚轮缩放，按住右键拖动旋转视角。", 24, FlatUi.InkMuted,
            TextAnchor.MiddleRight, new Vector2(180f, -166f), new Vector2(560f, 40f));
    }

    private void BuildCodex(Transform panel)
    {
        BuildModalHeader(panel, "图鉴", "六位英雄，各有自己的站位、技能与成长方向。");

        FlatUi.CreateButton(panel, "HeroesTab", "英雄", new Vector2(-500f, 215f), new Vector2(240f, 58f), 30,
            codexTab == "heroes" ? FlatButtonStyle.Primary : FlatButtonStyle.Secondary,
            () => { codexTab = "heroes"; RebuildModal(); });
        FlatUi.CreateButton(panel, "RulesTab", "玩法", new Vector2(-230f, 215f), new Vector2(240f, 58f), 30,
            codexTab == "rules" ? FlatButtonStyle.Primary : FlatButtonStyle.Secondary,
            () => { codexTab = "rules"; RebuildModal(); });

        if (codexTab == "heroes") BuildHeroCodex(panel);
        else BuildRulesCodex(panel);
    }

    private void BuildHeroCodex(Transform panel)
    {
        if (content == null || content.HeroCount == 0)
        {
            FlatUi.CreateText(panel, "MissingContent", "英雄数据暂未载入，请重新生成英雄图鉴数据。", 32, FlatUi.InkSoft,
                TextAnchor.MiddleCenter, new Vector2(0f, -50f), new Vector2(1100f, 80f));
            return;
        }

        for (int i = 0; i < content.HeroCount; i++)
        {
            HeroDefinition hero = content.HeroList[i];
            int column = i % 2;
            int row = i / 2;
            Vector2 position = new Vector2(column == 0 ? -325f : 325f, 88f - row * 172f);
            Image card = FlatUi.CreateSurface(panel, "HeroCard" + i, position, new Vector2(630f, 170f), FlatUi.GreenDock, false);

            Color accent = hero.accent.a > 0.01f ? hero.accent : FlatUi.InkSoft;
            Image chip = FlatUi.CreateSurface(card.transform, "GlyphChip", new Vector2(-257f, 0f), new Vector2(78f, 78f),
                new Color(accent.r, accent.g, accent.b, 0.24f), false);
            FlatUi.CreateText(chip.transform, "Glyph", string.IsNullOrEmpty(hero.glyph) ? hero.displayName.Substring(0, 1) : hero.glyph,
                40, FlatUi.Ink, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(74f, 70f));

            FlatUi.CreateText(card.transform, "Name", hero.displayName, 29, FlatUi.Ink, TextAnchor.MiddleLeft,
                new Vector2(-5f, 48f), new Vector2(390f, 40f));
            FlatUi.CreateText(card.transform, "Tagline", hero.tagline, 20, accent, TextAnchor.MiddleRight,
                new Vector2(235f, 48f), new Vector2(140f, 34f));
            FlatUi.CreateText(card.transform, "Cost", "部署 ¥" + hero.cost + "  ·  升级 ¥" + hero.upgradeCost, 20, FlatUi.InkMuted,
                TextAnchor.MiddleLeft, new Vector2(-5f, 16f), new Vector2(390f, 28f));
            FlatUi.CreateText(card.transform, "Special", hero.specialText, 18, FlatUi.InkSoft, TextAnchor.MiddleLeft,
                new Vector2(50f, -38f), new Vector2(500f, 78f), true);
        }
    }

    private void BuildRulesCodex(Transform panel)
    {
        Image card = FlatUi.CreateSurface(panel, "RulesCard", new Vector2(0f, -85f), new Vector2(1280f, 500f), FlatUi.GreenDock, false);
        string[] lines =
        {
            "01   选中英雄后点可部署格，即可部署；每位英雄同时只能在场一个。",
            "02   近战只能站石路，远程与奶妈只能站塔墙；石路近战会拦路。",
            "03   英雄可升 1 级，升级在本局永久保留。主动退下返还 80%，冷却 8 秒。",
            "04   阵亡后需等待各自的冷却时间。远程敌人会停下来攻击范围内的英雄。",
            "05   首波准备 25 秒，之后每波清完准备 15 秒并缓慢回复生命。",
            "06   每 20 秒得 20 军饷；漏怪超过该难度上限即失败，守住 12 波获胜。",
            "07   通关简单解锁正常，通关正常解锁困难；再次挑战会保留所选难度。"
        };
        for (int i = 0; i < lines.Length; i++)
        {
            FlatUi.CreateText(card.transform, "Rule" + i, lines[i], 25, FlatUi.InkSoft, TextAnchor.MiddleLeft,
                new Vector2(0f, 176f - i * 60f), new Vector2(1160f, 52f));
        }
    }

    private void OnDestroy()
    {
        if (canvas != null)
            Destroy(canvas.gameObject);
    }
}
