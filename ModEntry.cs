using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewModdingAPI;
using StardewValley;
using StardewValley.GameData.Weapons;
using StardewValley.Menus;
using StardewValley.Tools;

namespace CJBWeaponForgeExtension;

public sealed class ModEntry : Mod
{
    private readonly List<WeaponChoice> weapons = new();

    public override void Entry(IModHelper helper)
    {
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

            weapon.speed.Value = stats.Speed;
            // 正数增加击退距离，负数缩短击退距离；0 保持原版值。
            weapon.knockback.Value = Math.Max(0f,
                weapon.defaultKnockBackForThisType(weapon.type.Value) + stats.Weight / 10f);
            weapon.addedDefense.Value = stats.Defense;
            weapon.addedPrecision.Value = stats.Precision;
            weapon.addedAreaOfEffect.Value = stats.Area;
            weapon.critChance.Value = Math.Clamp(0.02f + stats.CritChance * 0.02f, 0f, 1f);
            weapon.critMultiplier.Value = Math.Max(0f, 3f + stats.CritPower * 0.02f);
            weapon.minDamage.Value = stats.MinDamage;
            weapon.maxDamage.Value = stats.MaxDamage;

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
    private readonly string[] labels = { "速度", "重量（击退距离）", "防御", "精准", "攻击范围", "暴击率加成", "暴击威力加成", "最低伤害", "最高伤害" };
    private readonly int[] values = new int[9];
    private int category = 3; // 0 剑，1 匕首，2 棍棒，3 全部
    private int selected;
    private int listOffset;
    private string status = "选择武器并调整属性。";
    private const int PanelWidth = 1000;
    private const int PanelHeight = 700;
    private const int RowHeight = 38;
    private const int VisibleWeapons = 7;

    private IEnumerable<ModEntry.WeaponChoice> Filtered =>
        category == 3 ? allChoices :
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
        new(xPositionOnScreen + 170 + index * 185, yPositionOnScreen + 78, 165, 48);
    private Rectangle CreateButton => new(xPositionOnScreen + 390, yPositionOnScreen + 620, 230, 58);
    private Rectangle CloseButton => new(xPositionOnScreen + 940, yPositionOnScreen + 16, 42, 40);

    private void ResetDamageDefaults()
    {
        var choices = CurrentChoices;
        if (choices.Count == 0) { selected = 0; values[7] = 0; values[8] = 0; return; }
        selected = Math.Clamp(selected, 0, choices.Count - 1);
        if (ItemRegistry.Create("(W)" + choices[selected].Id) is MeleeWeapon weapon)
        {
            values[7] = weapon.minDamage.Value;
            values[8] = weapon.maxDamage.Value;
        }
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
        if (CloseButton.Contains(x, y)) { exitThisMenu(); return; }

        for (int i = 0; i < 4; i++)
            if (CategoryButton(i).Contains(x, y)) { ChangeCategory(i); return; }

        var choices = CurrentChoices;
        for (int i = 0; i < VisibleWeapons; i++)
        {
            Rectangle itemRect = new(xPositionOnScreen + 28, yPositionOnScreen + 190 + i * 48, 260, 44);
            int index = listOffset + i;
            if (itemRect.Contains(x, y) && index < choices.Count)
            {
                selected = index;
                ResetDamageDefaults();
                Game1.playSound("shwip");
                return;
            }
        }

        for (int i = 0; i < labels.Length; i++)
        {
            int rowY = yPositionOnScreen + 185 + i * RowHeight;
            Rectangle minus = new(xPositionOnScreen + 690, rowY, 36, 32);
            Rectangle plus = new(xPositionOnScreen + 835, rowY, 36, 32);
            if (minus.Contains(x, y)) { values[i]--; Game1.playSound("shwip"); return; }
            if (plus.Contains(x, y)) { values[i]++; Game1.playSound("shwip"); return; }
        }

        if (CreateButton.Contains(x, y) && choices.Count > 0)
        {
            if (values[7] < 0 || values[8] < values[7])
            {
                status = "伤害范围无效：最高伤害不能小于最低伤害。";
                Game1.playSound("cancel");
                return;
            }

            mod.CreateWeapon(choices[selected].Id, new WeaponForgeStats
            {
                Speed = values[0], Weight = values[1], Defense = values[2],
                Precision = values[3], Area = values[4], CritChance = values[5],
                CritPower = values[6], MinDamage = values[7], MaxDamage = values[8]
            });
            status = "已提交生成；请检查背包。";
            Game1.playSound("coin");
        }
    }

    public override void receiveScrollWheelAction(int direction)
    {
        var choices = CurrentChoices;
        if (choices.Count == 0) return;
        selected = Math.Clamp(selected + (direction < 0 ? 1 : -1), 0, choices.Count - 1);
        if (selected < listOffset) listOffset = selected;
        if (selected >= listOffset + VisibleWeapons) listOffset = selected - VisibleWeapons + 1;
        ResetDamageDefaults();
    }

    public override void draw(SpriteBatch b)
    {
        b.Draw(Game1.fadeToBlackRect, Game1.graphics.GraphicsDevice.Viewport.Bounds, Color.Black * 0.55f);
        IClickableMenu.drawTextureBox(b, xPositionOnScreen, yPositionOnScreen, PanelWidth, PanelHeight, Color.White);
        b.DrawString(Game1.dialogueFont, "CJB 武器洗练扩展", new Vector2(xPositionOnScreen + 34, yPositionOnScreen + 22), Game1.textColor);
        IClickableMenu.drawTextureBox(b, CloseButton.X, CloseButton.Y, CloseButton.Width, CloseButton.Height, Color.White);
        b.DrawString(Game1.dialogueFont, "×", new Vector2(CloseButton.X + 10, CloseButton.Y + 1), Color.Firebrick);

        string[] tabs = { "剑", "匕首", "棍棒", "全部" };
        for (int i = 0; i < tabs.Length; i++)
        {
            Rectangle r = CategoryButton(i);
            IClickableMenu.drawTextureBox(b, r.X, r.Y, r.Width, r.Height, i == category ? Color.Gold : Color.White);
            b.DrawString(Game1.dialogueFont, tabs[i], new Vector2(r.X + 48, r.Y + 8), Game1.textColor);
        }

        b.DrawString(Game1.dialogueFont, "选择武器", new Vector2(xPositionOnScreen + 35, yPositionOnScreen + 145), Game1.textColor);
        b.DrawString(Game1.dialogueFont, "洗练属性", new Vector2(xPositionOnScreen + 340, yPositionOnScreen + 145), Game1.textColor);
        b.DrawString(Game1.dialogueFont, "属性预览", new Vector2(xPositionOnScreen + 735, yPositionOnScreen + 145), Game1.textColor);

        var choices = CurrentChoices;
        for (int i = 0; i < VisibleWeapons; i++)
        {
            int index = listOffset + i;
            Rectangle r = new(xPositionOnScreen + 28, yPositionOnScreen + 190 + i * 48, 260, 44);
            if (index < choices.Count)
            {
                IClickableMenu.drawTextureBox(b, r.X, r.Y, r.Width, r.Height, index == selected ? Color.Gold : Color.White);
                b.DrawString(Game1.dialogueFont, choices[index].Name, new Vector2(r.X + 12, r.Y + 7), Game1.textColor);
            }
        }
        if (choices.Count == 0)
            b.DrawString(Game1.smallFont, "此分类没有武器", new Vector2(xPositionOnScreen + 45, yPositionOnScreen + 205), Game1.textColor);

        for (int i = 0; i < labels.Length; i++)
        {
            int rowY = yPositionOnScreen + 185 + i * RowHeight;
            b.DrawString(Game1.smallFont, labels[i], new Vector2(xPositionOnScreen + 330, rowY + 7), Game1.textColor);
            IClickableMenu.drawTextureBox(b, xPositionOnScreen + 690, rowY, 36, 32, Color.White);
            IClickableMenu.drawTextureBox(b, xPositionOnScreen + 835, rowY, 36, 32, Color.White);
            b.DrawString(Game1.dialogueFont, "−", new Vector2(xPositionOnScreen + 699, rowY), Game1.textColor);
            b.DrawString(Game1.dialogueFont, "+", new Vector2(xPositionOnScreen + 844, rowY), Game1.textColor);
            string value = i == 1 ? (values[i] > 0 ? "+" : "") + values[i] : (values[i] > 0 ? "+" : "") + values[i];
            Color valueColor = values[i] > 0 ? Color.MediumPurple : values[i] < 0 ? Color.ForestGreen : Game1.textColor;
            b.DrawString(Game1.dialogueFont, value, new Vector2(xPositionOnScreen + 755, rowY + 2), valueColor);
        }

        IClickableMenu.drawTextureBox(b, xPositionOnScreen + 720, yPositionOnScreen + 190, 250, 360, Color.White);
        string selectedName = choices.Count == 0 ? "未选择武器" : choices[selected].Name;
        b.DrawString(Game1.dialogueFont, selectedName, new Vector2(xPositionOnScreen + 750, yPositionOnScreen + 210), Game1.textColor);
        b.DrawString(Game1.smallFont, "加成预览", new Vector2(xPositionOnScreen + 750, yPositionOnScreen + 255), Game1.textColor);
        for (int i = 0; i < labels.Length; i++)
        {
            Color c = values[i] > 0 ? Color.MediumPurple : values[i] < 0 ? Color.ForestGreen : Game1.textColor;
            string v = (values[i] > 0 ? "+" : "") + values[i];
            b.DrawString(Game1.smallFont, labels[i] + "：" + v, new Vector2(xPositionOnScreen + 742, yPositionOnScreen + 285 + i * 28), c);
        }

        IClickableMenu.drawTextureBox(b, xPositionOnScreen + 28, yPositionOnScreen + 555, 940, 52, Color.White);
        b.DrawString(Game1.smallFont, "重量（击退）：负数缩短敌人被击退的距离；正数增加击退距离；0 保持原版效果。", new Vector2(xPositionOnScreen + 48, yPositionOnScreen + 568), Game1.textColor);
        b.DrawString(Game1.smallFont, status, new Vector2(xPositionOnScreen + 35, yPositionOnScreen + 625), Game1.textColor);
        IClickableMenu.drawTextureBox(b, CreateButton.X, CreateButton.Y, CreateButton.Width, CreateButton.Height, Color.White);
        b.DrawString(Game1.dialogueFont, "生成武器", new Vector2(CreateButton.X + 52, CreateButton.Y + 12), Game1.textColor);
        b.DrawString(Game1.smallFont, "生成后放入背包", new Vector2(xPositionOnScreen + 45, yPositionOnScreen + 638), Game1.textColor);
        drawMouse(b);
    }
}
