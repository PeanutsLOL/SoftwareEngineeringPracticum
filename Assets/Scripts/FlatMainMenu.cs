using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using System.Globalization;

/// <summary>
/// Runtime-built main menu in the issue #5 flat medieval garrison language:
/// deep forest ground, parchment lettering, aged copper trim, stone-tablet actions
/// and heraldic emblems. The primary action opens the difficulty picker and the
/// other two actions stay inside the same framed modal canvas.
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
        FlatUi.CreateBackdrop(root, "GreenBackground");

        Image board = FlatUi.CreateFramedSurface(root, "Frame", new Vector2(0f, -5f), new Vector2(1720f, 950f),
            FlatUi.ForestPanel, FlatUi.BronzeLine, true, false);

        FlatUi.CreateIcon(board.transform, "Crest", "watchtower", new Vector2(0f, 376f), new Vector2(132f, 132f));
        FlatUi.CreateIcon(board.transform, "LeftStandard", "battle_flag", new Vector2(-590f, 145f), new Vector2(190f, 190f),
            new Color(1f, 1f, 1f, 0.92f));
        FlatUi.CreateIcon(board.transform, "RightStandard", "skull_banner", new Vector2(590f, 145f), new Vector2(190f, 190f),
            new Color(1f, 1f, 1f, 0.92f));
        FlatUi.CreateText(board.transform, "Eyebrow", "王 城 军 务  ·  守 城 录", 26, FlatUi.Gold,
            TextAnchor.MiddleCenter, new Vector2(0f, 302f), new Vector2(980f, 36f));
        Text title = FlatUi.CreateText(board.transform, "Title", "中世纪塔防", 142, FlatUi.Ink,
            TextAnchor.MiddleCenter, new Vector2(0f, 180f), new Vector2(1300f, 190f));
        title.fontStyle = FontStyle.Normal;
        FlatUi.CreateOrnament(board.transform, "TitleRule", new Vector2(0f, 72f), 460f, 36f, FlatUi.Gold);

        FlatUi.CreateButton(board.transform, "StartButton", "开始游戏", new Vector2(0f, -28f), new Vector2(640f, 154f), 60,
            FlatButtonStyle.Primary, OnStartClicked);
        FlatUi.CreateButton(board.transform, "SettingsButton", "设置", new Vector2(-172f, -190f), new Vector2(312f, 110f), 44,
            FlatButtonStyle.Secondary, () => OpenModal("settings"));
        FlatUi.CreateButton(board.transform, "CodexButton", "图鉴", new Vector2(172f, -190f), new Vector2(312f, 110f), 44,
            FlatButtonStyle.Secondary, () => OpenModal("codex"));

        FlatUi.CreateOrnament(board.transform, "FooterRule", new Vector2(0f, -352f), 300f, 24f,
            new Color(FlatUi.BronzeLine.r, FlatUi.BronzeLine.g, FlatUi.BronzeLine.b, 0.9f));
        footerLeft = FlatUi.CreateText(board.transform, "FooterLeft", "部署英雄 · 布置防线 · 撑过敌潮", 24, FlatUi.InkMuted,
            TextAnchor.MiddleLeft, new Vector2(-425f, -410f), new Vector2(760f, 44f));
        footerRight = FlatUi.CreateText(board.transform, "FooterRight", "简单 · 正常 · 困难 · 无尽", 24, FlatUi.InkMuted,
            TextAnchor.MiddleRight, new Vector2(425f, -410f), new Vector2(760f, 44f));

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

        FlatUi.CreateFullDim(modalRoot, "Dim", new Color(0.018f, 0.034f, 0.025f, 0.86f));
        Image panel = FlatUi.CreateFramedSurface(modalRoot, "Panel", Vector2.zero, new Vector2(1460f, 880f),
            FlatUi.ForestPanel, FlatUi.Gold, true, true);

        if (currentPage == "settings")
            BuildSettings(panel.transform);
        else
            BuildCodex(panel.transform);
    }

    private void BuildModalHeader(Transform panel, string titleText, string subtitleText = null)
    {
        FlatUi.CreateIcon(panel, "HeaderEmblem", currentPage == "settings" ? "watchtower" : "battle_flag",
            new Vector2(-672f, 350f), new Vector2(88f, 88f));
        FlatUi.CreateText(panel, "ModalTitle", titleText, 64, FlatUi.Ink,
            TextAnchor.MiddleLeft, new Vector2(-280f, 350f), new Vector2(680f, 86f));
        FlatUi.CreateOrnament(panel, "HeaderRule", new Vector2(-365f, 294f), 250f, 22f, FlatUi.Gold);
        if (!string.IsNullOrEmpty(subtitleText))
            FlatUi.CreateText(panel, "ModalSubtitle", subtitleText, 26, FlatUi.InkSoft,
                TextAnchor.MiddleLeft, new Vector2(-120f, 252f), new Vector2(1000f, 44f));
        FlatUi.CreateButton(panel, "CloseButton", "关闭", new Vector2(580f, -384f), new Vector2(210f, 58f), 30,
            FlatButtonStyle.Secondary, CloseModal);
    }

    private void BuildSettings(Transform panel)
    {
        BuildModalHeader(panel, "设置", "调整到最适合你的操作手感。设置会自动保存。");

        Image card = FlatUi.CreateFramedSurface(panel, "SettingsCard", new Vector2(0f, -30f), new Vector2(1080f, 420f),
            FlatUi.ForestRaised, FlatUi.BronzeLine, false, false);

        FlatUi.CreateText(card.transform, "VolumeTitle", "主音量", 40, FlatUi.Ink,
            TextAnchor.MiddleLeft, new Vector2(-240f, 125f), new Vector2(420f, 62f));
        Text volumeValue = FlatUi.CreateText(card.transform, "VolumeValue", Mathf.RoundToInt(GameSettings.MasterVolume * 100f) + "%", 32, FlatUi.GoldBright,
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
        Text sensitivityValue = FlatUi.CreateText(card.transform, "SensitivityValue", GameSettings.CameraSensitivity.ToString("0.00") + "×", 32, FlatUi.GoldBright,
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
        BuildModalHeader(panel, "图鉴");

        string[] ids = { "HeroesTab", "EnemiesTab", "OrdersTab", "SkillsTab", "RulesTab" };
        string[] keys = { "heroes", "enemies", "orders", "skills", "rules" };
        string[] labels = { "英雄", "敌人", "军令", "技能", "玩法" };
        float[] xs = { -500f, -250f, 0f, 250f, 500f };
        for (int i = 0; i < keys.Length; i++)
        {
            string key = keys[i];
            FlatUi.CreateButton(panel, ids[i], labels[i], new Vector2(xs[i], 245f), new Vector2(240f, 58f), 30,
                codexTab == key ? FlatButtonStyle.Primary : FlatButtonStyle.Secondary,
                () => { codexTab = key; RebuildModal(); });
        }

        if (codexTab == "enemies") BuildEnemyCodex(panel);
        else if (codexTab == "orders") BuildOrdersCodex(panel);
        else if (codexTab == "skills") BuildSkillsCodex(panel);
        else if (codexTab == "rules") BuildRulesCodex(panel);
        else BuildHeroCodex(panel);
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
            Vector2 position = new Vector2(column == 0 ? -325f : 325f, 110f - row * 172f);
            Image card = FlatUi.CreateFramedSurface(panel, "HeroCard" + i, position, new Vector2(630f, 170f),
                FlatUi.ForestRaised, FlatUi.BronzeLine, false, false);

            Color accent = hero.accent.a > 0.01f ? hero.accent : FlatUi.InkSoft;
            Image chip = FlatUi.CreateFramedSurface(card.transform, "GlyphChip", new Vector2(-257f, 0f), new Vector2(78f, 78f),
                FlatUi.ForestSlot, new Color(accent.r, accent.g, accent.b, 0.9f), false, false);
            FlatUi.CreateText(chip.transform, "Glyph", string.IsNullOrEmpty(hero.glyph) ? hero.displayName.Substring(0, 1) : hero.glyph,
                40, Color.Lerp(accent, FlatUi.Ink, 0.28f), TextAnchor.MiddleCenter, Vector2.zero, new Vector2(74f, 70f));

            FlatUi.CreateText(card.transform, "Name", hero.displayName, 29, FlatUi.Ink, TextAnchor.MiddleLeft,
                new Vector2(-5f, 48f), new Vector2(390f, 40f));
            FlatUi.CreateText(card.transform, "Tagline", hero.tagline, 20, Color.Lerp(accent, FlatUi.Ink, 0.35f), TextAnchor.MiddleRight,
                new Vector2(235f, 48f), new Vector2(140f, 34f));
            string school = hero.kind == HeroKind.Mage ? "法术输出"
                : hero.kind == HeroKind.Cleric ? "治疗" : "物理输出";
            string costText = "部署 ¥" + hero.cost + " · 升级 ¥" + hero.upgradeCost + " · " + school
                + " · 冷却 " + Number(content.retreatCooldown) + "s";
            FlatUi.CreateText(card.transform, "Cost", costText, 18, FlatUi.InkMuted,
                TextAnchor.MiddleLeft, new Vector2(-5f, 15f), new Vector2(400f, 26f));

            string attackLabel = hero.kind == HeroKind.Cleric ? "治疗 " : "攻击 ";
            string stats = "生命 " + hero.maxHp[0] + "→" + hero.maxHp[1]
                + " · " + attackLabel + Number(hero.power[0]) + "→" + Number(hero.power[1])
                + " · 间隔 " + Number(hero.interval[0]) + "s→" + Number(hero.interval[1]) + "s"
                + " · 射程 " + Number(hero.range[0]) + "→" + Number(hero.range[1]);
            FlatUi.CreateText(card.transform, "Stats", stats, 15, FlatUi.InkSoft, TextAnchor.MiddleLeft,
                new Vector2(20f, -11f), new Vector2(445f, 22f));
            FlatUi.CreateText(card.transform, "Special", hero.specialText, 16, FlatUi.InkSoft, TextAnchor.MiddleLeft,
                new Vector2(50f, -52f), new Vector2(500f, 52f), true);
        }
    }

    private void BuildEnemyCodex(Transform panel)
    {
        if (content == null || content.EnemyCount == 0)
        {
            FlatUi.CreateText(panel, "MissingContent", "敌人数据暂未载入，请重新生成图鉴数据。", 32, FlatUi.InkSoft,
                TextAnchor.MiddleCenter, new Vector2(0f, -50f), new Vector2(1100f, 80f));
            return;
        }

        for (int i = 0; i < content.EnemyCount; i++)
        {
            EnemyDefinition enemy = content.EnemyList[i];
            int column = i % 2;
            int row = i / 2;
            Vector2 position = new Vector2(column == 0 ? -325f : 325f, 110f - row * 172f);
            Image card = FlatUi.CreateFramedSurface(panel, "EnemyCard" + i, position, new Vector2(630f, 170f),
                FlatUi.ForestRaised, FlatUi.BronzeLine, false, false);

            Image chip = FlatUi.CreateFramedSurface(card.transform, "GlyphChip", new Vector2(-257f, 0f), new Vector2(78f, 78f),
                FlatUi.ForestSlot, FlatUi.Gold, false, false);
            string glyph = string.IsNullOrEmpty(enemy.glyph)
                ? enemy.displayName.Substring(0, 1) : enemy.glyph;
            FlatUi.CreateText(chip.transform, "Glyph", glyph, 38, FlatUi.GoldBright,
                TextAnchor.MiddleCenter, Vector2.zero, new Vector2(74f, 70f));

            FlatUi.CreateText(card.transform, "Name", enemy.displayName, 29, FlatUi.Ink,
                TextAnchor.MiddleLeft, new Vector2(-5f, 48f), new Vector2(390f, 40f));
            FlatUi.CreateText(card.transform, "Tagline", enemy.tagline, 16, FlatUi.Gold,
                TextAnchor.MiddleRight, new Vector2(155f, 48f), new Vector2(240f, 32f));

            string stats = "生命 " + Number(enemy.maxHp) + " · 攻击 " + Number(enemy.attackDamage)
                + " · 间隔 " + Number(enemy.attackInterval) + "s · 速度 " + Number(enemy.moveSpeed)
                + " · 射程 " + Number(enemy.attackRange);
            FlatUi.CreateText(card.transform, "Stats", stats, 15, FlatUi.InkSoft, TextAnchor.MiddleLeft,
                new Vector2(25f, -9f), new Vector2(450f, 22f));

            string meta = "物抗 " + enemy.physicalDamageReductionPercent + "% · 法抗 "
                + enemy.magicalDamageReductionPercent + "% · 受物伤 +"
                + enemy.physicalDamageAmplificationPercent + "% · 受法伤 +"
                + enemy.magicalDamageAmplificationPercent + "% · 赏金 ¥" + enemy.bounty;
            FlatUi.CreateText(card.transform, "Meta", meta, 14, FlatUi.InkMuted, TextAnchor.MiddleLeft,
                new Vector2(25f, -31f), new Vector2(450f, 22f));

            FlatUi.CreateText(card.transform, "Special", EnemySpecialText(enemy), 15, FlatUi.InkSoft,
                TextAnchor.MiddleLeft, new Vector2(50f, -59f), new Vector2(500f, 44f), true);
        }
    }

    private void BuildOrdersCodex(Transform panel)
    {
        if (content == null || content.ArmyOrderCount == 0)
        {
            FlatUi.CreateText(panel, "MissingContent", "军令数据暂未载入，请重新生成图鉴数据。", 32, FlatUi.InkSoft,
                TextAnchor.MiddleCenter, new Vector2(0f, -50f), new Vector2(1100f, 80f));
            return;
        }

        for (int i = 0; i < content.ArmyOrderCount; i++)
        {
            ArmyOrderDefinition order = content.ArmyOrderList[i];
            int column = i % 3;
            int row = i / 3;
            float x = column == 0 ? -428f : column == 1 ? 0f : 428f;
            Vector2 position = new Vector2(x, 147f - row * 102f);
            Image card = FlatUi.CreateFramedSurface(panel, "OrderCard" + i, position, new Vector2(408f, 96f),
                FlatUi.ForestRaised, FlatUi.BronzeLine, false, false);

            Color accent = order.accent.a > 0.01f ? order.accent : FlatUi.Gold;
            Image chip = FlatUi.CreateFramedSurface(card.transform, "GlyphChip", new Vector2(-158f, 0f), new Vector2(64f, 64f),
                FlatUi.ForestSlot, new Color(accent.r, accent.g, accent.b, 0.9f), false, false);
            FlatUi.CreateText(chip.transform, "Glyph", string.IsNullOrEmpty(order.glyph) ? "令" : order.glyph,
                31, Color.Lerp(accent, FlatUi.Ink, 0.3f), TextAnchor.MiddleCenter, Vector2.zero, new Vector2(60f, 58f));
            FlatUi.CreateText(card.transform, "Name", order.displayName, 24, FlatUi.Ink,
                TextAnchor.MiddleLeft, new Vector2(24f, 21f), new Vector2(284f, 30f));
            FlatUi.CreateText(card.transform, "Description", order.description, 16, FlatUi.InkSoft,
                TextAnchor.UpperLeft, new Vector2(24f, -13f), new Vector2(284f, 44f), true);
        }

        FlatUi.CreateText(panel, "OrdersNote",
            "每 " + content.armyOrderEveryWaves + " 波 · " + content.armyOrderChoices
                + " 选 1 · 立即生效并整局保留 · 无尽可无限叠层",
            18, FlatUi.InkMuted, TextAnchor.MiddleLeft, new Vector2(-240f, -334f), new Vector2(760f, 32f));
    }

    private void BuildSkillsCodex(Transform panel)
    {
        if (content == null)
        {
            FlatUi.CreateText(panel, "MissingContent", "技能数据暂未载入，请重新生成图鉴数据。", 32, FlatUi.InkSoft,
                TextAnchor.MiddleCenter, new Vector2(0f, -50f), new Vector2(1100f, 80f));
            return;
        }

        float burnTotal = content.fireOilBurnDamagePerSecond * content.fireOilBurnDuration;
        string fireDescription = "点击任意地面，" + Number(content.fireOilRadius) + " 格内的敌人立刻受到 "
            + Number(content.fireOilDamage) + " 点法术伤害，并灼烧 " + Number(content.fireOilBurnDuration)
            + " 秒，每秒 " + Number(content.fireOilBurnDamagePerSecond) + " 点法术伤害（合计 "
            + Number(burnTotal) + " 点）。";
        BuildSkillCard(panel, "FireOilCard", "火", "火油", new Color(0.93f, 0.55f, 0.30f),
            "军饷 ¥" + content.fireOilCost, "每波 " + content.fireOilUsesPerWave + " 次 · 仅战斗中使用",
            fireDescription, "点技能按钮，再点地面释放；右键 / Esc 可取消瞄准。", new Vector2(-323f, 65f));

        string rockDescription = "点击任意地面，" + Number(content.rockfallRadius) + " 格内的敌人受到 "
            + Number(content.rockfallDamage) + " 点物理伤害，并眩晕 " + Number(content.rockfallStunSeconds) + " 秒。";
        BuildSkillCard(panel, "RockfallCard", "落", "落石", new Color(0.77f, 0.80f, 0.45f),
            "军饷 ¥" + content.rockfallCost, "本场 " + content.rockfallUsesPerBattle + " 次 · 仅战斗中使用",
            rockDescription, "点技能按钮，再点地面释放；右键 / Esc 可取消瞄准。", new Vector2(323f, 65f));

        Image help = FlatUi.CreateFramedSurface(panel, "SkillHelpCard", new Vector2(0f, -206f), new Vector2(1280f, 200f),
            FlatUi.ForestSlot, FlatUi.BronzeLine, false, false);
        FlatUi.CreateText(help.transform, "HelpTitle", "操作提示", 26, FlatUi.Ink, TextAnchor.MiddleLeft,
            new Vector2(-360f, 70f), new Vector2(500f, 32f));
        string[] hints =
        {
            "01  点英雄卡 → 点布防格 → 点 √ 确认部署；红格不可站，点 × 或右键取消。",
            "02  点击已部署英雄可升级或退下；主动退下返还已投入的 60%，冷却 8 秒。",
            "03  技能：Q 火油、E 落石，点技能后点地面；右键 / Esc 取消。T 提前开战；右上角为主菜单 / 重新挑战 / 设置 / 暂停 / 加速。",
            "04  视角：WASD / 方向键平移，空格 / Ctrl 升降，滚轮缩放，右键拖动旋转，Shift 快移。"
        };
        for (int i = 0; i < hints.Length; i++)
        {
            FlatUi.CreateText(help.transform, "Hint" + i, hints[i], 18, FlatUi.InkSoft, TextAnchor.MiddleLeft,
                new Vector2(0f, 30f - i * 30f), new Vector2(1160f, 26f));
        }
    }

    private void BuildSkillCard(Transform panel, string cardName, string glyph, string title, Color accent,
        string costText, string limitText, string description, string hint, Vector2 position)
    {
        Image card = FlatUi.CreateFramedSurface(panel, cardName, position, new Vector2(630f, 260f),
            FlatUi.ForestRaised, FlatUi.BronzeLine, false, false);
        FlatUi.CreateSurface(card.transform, "Accent", new Vector2(0f, 126f), new Vector2(180f, 4f), accent, false);
        Image chip = FlatUi.CreateFramedSurface(card.transform, "GlyphChip", new Vector2(-256f, 40f), new Vector2(74f, 74f),
            FlatUi.ForestSlot, new Color(accent.r, accent.g, accent.b, 0.9f), false, false);
        FlatUi.CreateText(chip.transform, "Glyph", glyph, 34, Color.Lerp(accent, FlatUi.Ink, 0.25f), TextAnchor.MiddleCenter,
            Vector2.zero, new Vector2(70f, 66f));
        FlatUi.CreateText(card.transform, "Name", title, 34, FlatUi.Ink, TextAnchor.MiddleLeft,
            new Vector2(-60f, 78f), new Vector2(300f, 44f));
        FlatUi.CreateText(card.transform, "Cost", costText, 23, FlatUi.Gold, TextAnchor.MiddleRight,
            new Vector2(238f, 78f), new Vector2(130f, 40f));
        FlatUi.CreateText(card.transform, "Limit", limitText, 19, FlatUi.InkMuted, TextAnchor.MiddleLeft,
            new Vector2(30f, 39f), new Vector2(470f, 28f));
        FlatUi.CreateText(card.transform, "Description", description, 20, FlatUi.InkSoft, TextAnchor.UpperLeft,
            new Vector2(30f, -20f), new Vector2(470f, 88f), true);
        FlatUi.CreateText(card.transform, "Hint", hint, 17, FlatUi.InkMuted, TextAnchor.MiddleLeft,
            new Vector2(30f, -103f), new Vector2(470f, 26f));
    }

    private void BuildRulesCodex(Transform panel)
    {
        Image card = FlatUi.CreateFramedSurface(panel, "RulesCard", new Vector2(0f, -55f), new Vector2(1280f, 510f),
            FlatUi.ForestRaised, FlatUi.BronzeLine, false, false);
        string[] lines = BuildRuleLines();
        float top = 210f;
        for (int i = 0; i < lines.Length; i++)
        {
            int lineCount = 1;
            for (int c = 0; c < lines[i].Length; c++)
                if (lines[i][c] == '\n') lineCount++;
            float h = lineCount > 1 ? 56f : 30f;
            Image rowCard = FlatUi.CreateSurface(card.transform, "RuleCard" + i,
                new Vector2(0f, top - h * 0.5f), new Vector2(1210f, h),
                new Color(0.02f, 0.05f, 0.035f, 0.42f), false);
            FlatUi.CreateText(rowCard.transform, "Rule" + i, lines[i], 18, FlatUi.InkSoft,
                TextAnchor.UpperLeft, Vector2.zero, new Vector2(1160f, h - 2f), true);
            top -= h + 4f;
        }
    }

    private string[] BuildRuleLines()
    {
        DifficultyDefinition easy = content != null ? content.GetDifficulty(DifficultyTier.Easy) : null;
        DifficultyDefinition normal = content != null ? content.GetDifficulty(DifficultyTier.Normal) : null;
        DifficultyDefinition hard = content != null ? content.GetDifficulty(DifficultyTier.Hard) : null;
        DifficultyDefinition endless = content != null ? content.GetDifficulty(DifficultyTier.Endless) : null;
        if (content == null || easy == null || normal == null || hard == null || endless == null)
            return new[] { "图鉴数据暂未载入，请重新生成图鉴数据。" };

        return new[]
        {
            "01  目标：守 " + content.WaveCount + " 波。简单 / 正常 / 困难最多漏 " + easy.leakLimit
                + " / " + normal.leakLimit + " / " + hard.leakLimit + " 只，超出即败；通关当前难度解锁下一档。",
            "02  无尽：通关困难后解锁，漏 " + endless.leakLimit + " 只即败。清完第 " + content.WaveCount
                + " 波后继续迎战无限波次，最高波次会自动记录。",
            "03  无尽成长：第 " + (content.WaveCount + 1) + " 波起每波敌人生命 +"
                + Number(content.endlessHealthGrowthPerWave * 100f) + "%、攻击 +"
                + Number(content.endlessAttackGrowthPerWave * 100f) + "%；每 " + content.endlessSpeedGrowthEveryWaves
                + " 波移动速度再 +" + Number(content.endlessSpeedGrowthPerWave * 100f) + "%。",
            "04  军令：每 " + content.armyOrderEveryWaves + " 波从 " + content.armyOrderChoices
                + " 张军令中选 1 张，立即生效并整局保留；常规三档不重复，无尽可无限叠层。",
            "05  布防：最多同时上阵 4 位英雄，每位只能同时在场 1 个；点英雄卡，再点布防格并确认。",
            "06  地形：草地所有英雄可站；石路只限近战；塔墙只限远程和奶妈；只有石路近战会拦停敌人。",
            "07  军饷：开局 ¥" + content.startingMoney + "；每 " + Number(content.salaryInterval) + " 秒 +¥"
                + content.salaryAmount + "；击杀得赏金；提前开战每剩 2 秒 +¥1，最多 +¥12。",
            "08  升级与退下：每位英雄本局可升 1 级，升级永久保留；主动退下返还已投入的 "
                + content.retreatRefundPercent + "%，冷却 " + Number(content.retreatCooldown) + " 秒。",
            "09  准备与生命：首波准备 " + Number(content.firstWaveDelay) + " 秒，之后每波准备 "
                + Number(content.prepDuration) + " 秒；准备期每秒回复 " + Number(content.prepHealPerSecond * 100f)
                + "% 最大生命；阵亡后等 " + Number(content.retreatCooldown) + " 秒再部署（重新付部署费）。",
            "10  伤害：法师造成法术伤害，其余英雄物理；敌人物抗、法抗、物理易伤、法术易伤独立结算；盾卫减伤对全部伤害有效。",
            "11  索敌：射手打最靠前，法师打最密集，奶妈治血量百分比最低的友方；射手 / 法师可点敌人锁定。\n"
                + "       锁定：目标在射程内或起点→边界段有效；目标退到边界后自动解除，并恢复自动索敌。",
            "12  镜头：WASD / 方向键平移，空格 / Ctrl 升降，滚轮缩放，右键拖动旋转，Shift 快移；暂停时仍可移动视角。"
        };
    }

    private string EnemySpecialText(EnemyDefinition enemy)
    {
        if (enemy.supportHealer)
        {
            return "辅助：不攻击英雄；每 " + Number(enemy.healInterval) + " 秒治疗 " + Number(enemy.healRadius)
                + " 格内所有受伤的敌人 " + Number(enemy.healAmount) + " 点生命（不含自己）。";
        }

        if (enemy.boss)
        {
            EnemyDefinition summon = content != null ? content.GetEnemy(enemy.bossSummonKind) : null;
            string summonName = summon != null ? summon.displayName : enemy.bossSummonKind.ToString();
            return "近战首领：生命首次降到 " + Number(enemy.bossTriggerHealthPercent) + "% 时，眩晕 "
                + Number(enemy.bossStunRadius) + " 格内所有英雄 " + Number(enemy.bossStunSeconds)
                + " 秒，并召唤 " + enemy.bossSummonCount + " 只" + summonName + "（一次）。";
        }

        if (enemy.ranged)
            return "远程：停下脚步，攻击射程内的一名英雄；不会拦住路上英雄的推进。";

        if (enemy.physicalDamageReductionPercent >= 30)
            return "重甲近战：被石路上的近战英雄拦住才停下；物理抗性高，但受到的法术伤害更高。";

        return "近战：被石路上的近战英雄拦住时停下交战。";
    }

    private static string Number(float value)
    {
        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }

    private void OnDestroy()
    {
        if (canvas != null)
            Destroy(canvas.gameObject);
    }
}
