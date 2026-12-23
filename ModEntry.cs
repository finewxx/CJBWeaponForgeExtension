using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using HarmonyLib;
using StardewModdingAPI;
using StardewValley;
using StardewValley.GameData.Weapons;
using StardewValley.Menus;
using StardewValley.Tools;

namespace CJBWeaponForgeExtension;

public sealed class ModEntry : Mod
{
    private readonly List<WeaponChoice> weapons = new();
    private Harmony? harmony;

    public override void Entry(IModHelper helper)
    {
        harmony = new Harmony(ModManifest.UniqueID);
        try
        {
            WeaponForgeAffixPatches.Apply(harmony);
            Monitor.Log("已安装武器属性重算兼容补丁（不修改原版详情显示）。", LogLevel.Info);
        }
        catch (Exception ex)
        {
            Monitor.Log("安装洗练词条详情补丁失败：" + ex, LogLevel.Error);
        }

        helper.Events.GameLoop.SaveLoaded += (_, _) => LoadVanillaWeapons();
        helper.Events.Input.ButtonsChanged += OnButtonsChanged;
    }

    private void LoadVanillaWeapons()
    {
        weapons.Clear();
        try
        {
            var data = Game1.content.Load<Dictionary<string, WeaponData>>("Data/Weapons");
            foreach (string id in data.Keys.OrderBy(p => p, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    if (ItemRegistry.Create("(W)" + id) is MeleeWeapon weapon)
                        weapons.Add(new WeaponChoice(id, weapon.DisplayName, weapon.type.Value));
                }
                catch (Exception ex)
                {
                    Monitor.Log($"跳过无法创建的武器 {id}: {ex.Message}", LogLevel.Trace);
                }
            }
        }
        catch (Exception ex)
        {
            Monitor.Log("读取原版武器列表失败：" + ex, LogLevel.Error);
        }
    }

    private void OnButtonsChanged(object? sender, StardewModdingAPI.Events.ButtonsChangedEventArgs e)
    {
        if (!e.Pressed.Contains(SButton.F8) || !Context.IsWorldReady)
            return;

        if (Game1.activeClickableMenu is WeaponForgeMenu)
        {
            Game1.exitActiveMenu();
            Helper.Input.Suppress(SButton.F8);
            return;
        }

        if (Game1.activeClickableMenu is not null || Game1.eventUp || Game1.currentMinigame is not null)
            return;

        if (weapons.Count == 0)
            LoadVanillaWeapons();

        Game1.activeClickableMenu = new WeaponForgeMenu(this, weapons);
        Helper.Input.Suppress(SButton.F8);
    }

    internal void CreateWeapon(string id, WeaponForgeStats stats)
    {
        try
        {
            if (ItemRegistry.Create("(W)" + id) is not MeleeWeapon weapon)
            {
                Game1.addHUDMessage(new HUDMessage("所选项目不是近战武器。", HUDMessage.error_type));
                return;
            }

            // Validate the final damage range against this weapon's actual vanilla base stats.
            int finalMinDamage = weapon.minDamage.Value + stats.MinDamage;
            int finalMaxDamage = weapon.maxDamage.Value + stats.MaxDamage;
            if (finalMinDamage < 0 || finalMaxDamage < finalMinDamage)
            {
                Game1.addHUDMessage(new HUDMessage("伤害范围无效：最终最高伤害不能低于最终最低伤害，且伤害不能为负数。", HUDMessage.error_type));
                return;
            }

            // 将洗练结果作为独立词条保存，并在原始武器数值上叠加效果。
            // 不再用面板数值覆盖白板武器的数据。
            var affix = new WeaponForgeAffixData
            {
                Speed = stats.Speed,
                Weight = stats.Weight,
                Defense = stats.Defense,
                Precision = stats.Precision,
                Area = stats.Area,
                CritChance = stats.CritChance,
                CritPower = stats.CritPower,
                MinDamage = stats.MinDamage,
                MaxDamage = stats.MaxDamage
            };
            WeaponForgeAffixData.Apply(weapon, affix);

            Monitor.Log(
                $"生成武器词条：ID={id}, 原始属性保留，新增词条={System.Text.Json.JsonSerializer.Serialize(affix)}，" +
                $"实际击退={weapon.knockback.Value:0.###}",
                LogLevel.Info
            );

            Game1.player.addItemByMenuIfNecessary(weapon);
            Game1.addHUDMessage(new HUDMessage("已生成：" + weapon.DisplayName, HUDMessage.newQuest_type));
        }
        catch (Exception ex)
        {
            Monitor.Log("生成武器失败：" + ex, LogLevel.Error);
            Game1.addHUDMessage(new HUDMessage("生成失败，请查看 SMAPI 日志。", HUDMessage.error_type));
        }
    }

    internal sealed record WeaponChoice(string Id, string Name, int Type);
}

internal sealed class WeaponForgeStats
{
    public int Speed { get; set; }
    public int Weight { get; set; }
    public int Defense { get; set; }
    public int Precision { get; set; }
    public int Area { get; set; }
    public int CritChance { get; set; }
    public int CritPower { get; set; }
    public int MinDamage { get; set; }
    public int MaxDamage { get; set; }
}

internal sealed class WeaponForgeMenu : IClickableMenu
{
    private readonly ModEntry mod;
    private readonly List<ModEntry.WeaponChoice> allChoices;
    private readonly string[] labels =
    {
        "速度加成", "重量加成（击退距离）", "防御加成", "精准加成", "攻击范围加成",
        "暴击率加成", "暴击威力加成", "最低伤害加成", "最高伤害加成"
    };
    private readonly int[] values = new int[9];
    private int category = 3; // 0 剑，1 匕首，2 棍棒，3 全部
    private int selected;
    private int listOffset;
    private string status = "选择武器并调整属性。";

    private const int PanelWidth = 1100;
    private const int PanelHeight = 720;
    private const int RowHeight = 38;
    private const int VisibleWeapons = 7;

    // 1.6 的武器类型：1 匕首、2 棍棒、3 剑；部分旧数据会以 0 表示剑。
    private IEnumerable<ModEntry.WeaponChoice> Filtered =>
        category == 3 ? allChoices :
        category == 0 ? allChoices.Where(p => p.Type == 0 || p.Type == 3) :
        allChoices.Where(p => p.Type == category);

    private List<ModEntry.WeaponChoice> CurrentChoices => Filtered.ToList();

    public WeaponForgeMenu(ModEntry mod, List<ModEntry.WeaponChoice> choices)
        : base(0, 0, PanelWidth, PanelHeight, true)
    {
        this.mod = mod;
        allChoices = choices;
        xPositionOnScreen = Math.Max(0, (Game1.uiViewport.Width - PanelWidth) / 2);
        yPositionOnScreen = Math.Max(0, (Game1.uiViewport.Height - PanelHeight) / 2);
        ResetDamageDefaults();
    }

    private Rectangle CategoryButton(int index) =>
        new(xPositionOnScreen + 250 + index * 175, yPositionOnScreen + 78, 155, 46);

    private Rectangle CreateButton =>
        new(xPositionOnScreen + 435, yPositionOnScreen + 640, 230, 54);

    private Rectangle CloseButton =>
        new(xPositionOnScreen + 1040, yPositionOnScreen + 16, 42, 40);

    private Rectangle WeaponRow(int index) =>
        new(xPositionOnScreen + 26, yPositionOnScreen + 190 + index * 48, 250, 44);

    private Rectangle MinusButton(int index) =>
        new(xPositionOnScreen + 610, yPositionOnScreen + 185 + index * RowHeight, 36, 32);

    private Rectangle PlusButton(int index) =>
        new(xPositionOnScreen + 755, yPositionOnScreen + 185 + index * RowHeight, 36, 32);

    private void ResetDamageDefaults()
    {
        var choices = CurrentChoices;
        if (choices.Count == 0)
        {
            selected = 0;
            Array.Clear(values);
            return;
        }

        selected = Math.Clamp(selected, 0, choices.Count - 1);
        // All controls represent additional affixes; zero means leave the vanilla stat untouched.
        Array.Clear(values);
    }

    private void ChangeCategory(int next)
    {
        category = next;
        selected = 0;
        listOffset = 0;
        ResetDamageDefaults();
        Game1.playSound("shwip");
    }

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        base.receiveLeftClick(x, y, playSound);

        if (CloseButton.Contains(x, y))
        {
            exitThisMenu();
            return;
        }

        for (int i = 0; i < 4; i++)
        {
            if (CategoryButton(i).Contains(x, y))
            {
                ChangeCategory(i);
                return;
            }
        }

        var choices = CurrentChoices;
        for (int i = 0; i < VisibleWeapons; i++)
        {
            int index = listOffset + i;
            if (WeaponRow(i).Contains(x, y) && index < choices.Count)
            {
                selected = index;
                ResetDamageDefaults();
                Game1.playSound("shwip");
                return;
            }
        }

        for (int i = 0; i < labels.Length; i++)
        {
            if (MinusButton(i).Contains(x, y))
            {
                values[i]--;
                Game1.playSound("shwip");
                return;
            }

            if (PlusButton(i).Contains(x, y))
            {
                values[i]++;
                Game1.playSound("shwip");
                return;
            }
        }

        if (CreateButton.Contains(x, y) && choices.Count > 0)
        {
            mod.CreateWeapon(choices[selected].Id, new WeaponForgeStats
            {
                Speed = values[0],
                Weight = values[1],
                Defense = values[2],
                Precision = values[3],
                Area = values[4],
                CritChance = values[5],
                CritPower = values[6],
                MinDamage = values[7],
                MaxDamage = values[8]
            });

            status = "已提交生成；详情以背包中的武器属性为准。";
            Game1.playSound("coin");
        }
    }

    public override void receiveScrollWheelAction(int direction)
    {
        var choices = CurrentChoices;
        if (choices.Count == 0)
            return;

        selected = Math.Clamp(selected + (direction < 0 ? 1 : -1), 0, choices.Count - 1);
        if (selected < listOffset)
            listOffset = selected;
        if (selected >= listOffset + VisibleWeapons)
            listOffset = selected - VisibleWeapons + 1;

        ResetDamageDefaults();
    }

    public override void draw(SpriteBatch b)
    {
        b.Draw(Game1.fadeToBlackRect, Game1.graphics.GraphicsDevice.Viewport.Bounds, Color.Black * 0.55f);
        IClickableMenu.drawTextureBox(b, xPositionOnScreen, yPositionOnScreen, PanelWidth, PanelHeight, Color.White);

        b.DrawString(Game1.dialogueFont, "CJB 武器洗练扩展",
            new Vector2(xPositionOnScreen + 34, yPositionOnScreen + 22), Game1.textColor);

        IClickableMenu.drawTextureBox(b, CloseButton.X, CloseButton.Y, CloseButton.Width, CloseButton.Height, Color.White);
        b.DrawString(Game1.dialogueFont, "×",
            new Vector2(CloseButton.X + 10, CloseButton.Y + 1), Color.Firebrick);

        string[] tabs = { "剑", "匕首", "棍棒", "全部" };
        for (int i = 0; i < tabs.Length; i++)
        {
            Rectangle r = CategoryButton(i);
            IClickableMenu.drawTextureBox(b, r.X, r.Y, r.Width, r.Height,
                i == category ? Color.Gold : Color.White);
            b.DrawString(Game1.dialogueFont, tabs[i],
                new Vector2(r.X + 43, r.Y + 7), Game1.textColor);
        }

        b.DrawString(Game1.dialogueFont, "选择武器",
            new Vector2(xPositionOnScreen + 30, yPositionOnScreen + 145), Game1.textColor);
        b.DrawString(Game1.dialogueFont, "属性调整",
            new Vector2(xPositionOnScreen + 315, yPositionOnScreen + 145), Game1.textColor);
        b.DrawString(Game1.dialogueFont, "属性预览",
            new Vector2(xPositionOnScreen + 825, yPositionOnScreen + 145), Game1.textColor);

        var choices = CurrentChoices;
        for (int i = 0; i < VisibleWeapons; i++)
        {
            int index = listOffset + i;
            Rectangle r = WeaponRow(i);
            if (index < choices.Count)
            {
                IClickableMenu.drawTextureBox(b, r.X, r.Y, r.Width, r.Height,
                    index == selected ? Color.Gold : Color.White);
                b.DrawString(Game1.dialogueFont, choices[index].Name,
                    new Vector2(r.X + 10, r.Y + 7), Game1.textColor);
            }
        }

        if (choices.Count == 0)
        {
            b.DrawString(Game1.smallFont, "此分类没有武器",
                new Vector2(xPositionOnScreen + 42, yPositionOnScreen + 205), Game1.textColor);
        }

        // 四列固定：属性名、减号、数值、加号。预览从 x+810 开始，完全不占用操作列。
        for (int i = 0; i < labels.Length; i++)
        {
            int rowY = yPositionOnScreen + 185 + i * RowHeight;
            b.DrawString(Game1.smallFont, labels[i],
                new Vector2(xPositionOnScreen + 305, rowY + 7), Game1.textColor);

            Rectangle minus = MinusButton(i);
            Rectangle plus = PlusButton(i);
            IClickableMenu.drawTextureBox(b, minus.X, minus.Y, minus.Width, minus.Height, Color.White);
            IClickableMenu.drawTextureBox(b, plus.X, plus.Y, plus.Width, plus.Height, Color.White);

            b.DrawString(Game1.dialogueFont, "−",
                new Vector2(minus.X + 9, minus.Y), Game1.textColor);
            b.DrawString(Game1.dialogueFont, "+",
                new Vector2(plus.X + 9, plus.Y), Game1.textColor);

            string value = (values[i] > 0 ? "+" : "") + values[i];
            Color valueColor = values[i] > 0 ? Color.MediumPurple :
                values[i] < 0 ? Color.ForestGreen : Game1.textColor;
            b.DrawString(Game1.dialogueFont, value,
                new Vector2(xPositionOnScreen + 680, rowY + 2), valueColor);
        }

        // 独立预览列，不再覆盖中间的数值和按钮。
        IClickableMenu.drawTextureBox(b, xPositionOnScreen + 815, yPositionOnScreen + 190, 260, 365, Color.White);
        string selectedName = choices.Count == 0 ? "未选择武器" : choices[selected].Name;
        b.DrawString(Game1.dialogueFont, selectedName,
            new Vector2(xPositionOnScreen + 835, yPositionOnScreen + 210), Game1.textColor);
        b.DrawString(Game1.smallFont, "当前设置预览",
            new Vector2(xPositionOnScreen + 835, yPositionOnScreen + 250), Game1.textColor);

        for (int i = 0; i < labels.Length; i++)
        {
            Color c = values[i] > 0 ? Color.MediumPurple :
                values[i] < 0 ? Color.ForestGreen : Game1.textColor;
            string v = (values[i] > 0 ? "+" : "") + values[i];
            b.DrawString(Game1.smallFont, labels[i] + "：" + v,
                new Vector2(xPositionOnScreen + 832, yPositionOnScreen + 278 + i * 28), c);
        }

        IClickableMenu.drawTextureBox(b, xPositionOnScreen + 26, yPositionOnScreen + 555, 1048, 48, Color.White);
        b.DrawString(Game1.smallFont,
            "重量（击退）：负数缩短敌人被击退的距离；正数增加击退距离；0 保持原版效果。",
            new Vector2(xPositionOnScreen + 45, yPositionOnScreen + 568), Game1.textColor);

        b.DrawString(Game1.smallFont, status,
            new Vector2(xPositionOnScreen + 34, yPositionOnScreen + 612), Game1.textColor);

        IClickableMenu.drawTextureBox(b, CreateButton.X, CreateButton.Y,
            CreateButton.Width, CreateButton.Height, Color.White);
        b.DrawString(Game1.dialogueFont, "生成武器",
            new Vector2(CreateButton.X + 52, CreateButton.Y + 10), Game1.textColor);
        b.DrawString(Game1.smallFont, "生成后放入背包",
            new Vector2(xPositionOnScreen + 35, yPositionOnScreen + 657), Game1.textColor);

        drawMouse(b);
    }
}
