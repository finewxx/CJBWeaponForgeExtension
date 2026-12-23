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
                        weapons.Add(new WeaponChoice(id, weapon.DisplayName));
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
            weapon.knockback.Value = weapon.defaultKnockBackForThisType(weapon.type.Value) + stats.Weight / 10f;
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

    internal sealed record WeaponChoice(string Id, string Name);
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
    private readonly List<ModEntry.WeaponChoice> choices;
    private readonly string[] labels = { "速度", "重量/击退", "防御", "精准", "攻击范围", "暴击率加成", "暴击威力加成", "最低伤害", "最高伤害" };
    private readonly int[] values = new int[9];
    private int selected;
    private string status = "选择武器并调整属性，点击生成放入背包。";

    private const int PanelWidth = 900;
    private const int PanelHeight = 650;
    private const int RowHeight = 40;

    public WeaponForgeMenu(ModEntry mod, List<ModEntry.WeaponChoice> choices)
        : base(0, 0, PanelWidth, PanelHeight, true)
    {
        this.mod = mod;
        this.choices = choices;
        xPositionOnScreen = (Game1.uiViewport.Width - PanelWidth) / 2;
        yPositionOnScreen = (Game1.uiViewport.Height - PanelHeight) / 2;
        ResetDamageDefaults();
    }

    private void ResetDamageDefaults()
    {
        if (choices.Count == 0) return;
        if (ItemRegistry.Create("(W)" + choices[selected].Id) is MeleeWeapon weapon)
        {
            values[7] = weapon.minDamage.Value;
            values[8] = weapon.maxDamage.Value;
        }
    }

    private Rectangle PreviousButton => new(xPositionOnScreen + 280, yPositionOnScreen + 100, 44, 38);
    private Rectangle NextButton => new(xPositionOnScreen + 576, yPositionOnScreen + 100, 44, 38);
    private Rectangle CreateButton => new(xPositionOnScreen + 610, yPositionOnScreen + 555, 190, 58);
    private Rectangle CloseButton => new(xPositionOnScreen + 820, yPositionOnScreen + 18, 48, 42);

    public override void receiveLeftClick(int x, int y, bool playSound = true)
    {
        base.receiveLeftClick(x, y, playSound);
        if (CloseButton.Contains(x, y)) { exitThisMenu(); return; }

        if (PreviousButton.Contains(x, y) && choices.Count > 0)
        {
            selected = (selected - 1 + choices.Count) % choices.Count;
            ResetDamageDefaults();
            Game1.playSound("shwip");
            return;
        }
        if (NextButton.Contains(x, y) && choices.Count > 0)
        {
            selected = (selected + 1) % choices.Count;
            ResetDamageDefaults();
            Game1.playSound("shwip");
            return;
        }

        for (int i = 0; i < labels.Length; i++)
        {
            int rowY = yPositionOnScreen + 160 + i * RowHeight;
            Rectangle minus = new(xPositionOnScreen + 570, rowY, 38, 34);
            Rectangle plus = new(xPositionOnScreen + 720, rowY, 38, 34);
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
        if (choices.Count == 0) return;
        selected = (selected + (direction < 0 ? 1 : -1) + choices.Count) % choices.Count;
        ResetDamageDefaults();
    }

    public override void draw(SpriteBatch b)
    {
        b.Draw(Game1.fadeToBlackRect, Game1.graphics.GraphicsDevice.Viewport.Bounds, Color.Black * 0.55f);
        IClickableMenu.drawTextureBox(b, xPositionOnScreen, yPositionOnScreen, PanelWidth, PanelHeight, Color.White);
        b.DrawString(Game1.dialogueFont, "武器锻造控制面板", new Vector2(xPositionOnScreen + 36, yPositionOnScreen + 24), Game1.textColor);
        IClickableMenu.drawTextureBox(b, CloseButton.X, CloseButton.Y, CloseButton.Width, CloseButton.Height, Color.White);
        b.DrawString(Game1.dialogueFont, "×", new Vector2(CloseButton.X + 13, CloseButton.Y + 3), Game1.textColor);

        b.DrawString(Game1.smallFont, "选择原版近战武器（鼠标滚轮或左右按钮切换）", new Vector2(xPositionOnScreen + 38, yPositionOnScreen + 82), Game1.textColor);
        IClickableMenu.drawTextureBox(b, PreviousButton.X, PreviousButton.Y, PreviousButton.Width, PreviousButton.Height, Color.White);
        IClickableMenu.drawTextureBox(b, NextButton.X, NextButton.Y, NextButton.Width, NextButton.Height, Color.White);
        b.DrawString(Game1.dialogueFont, "‹", new Vector2(PreviousButton.X + 12, PreviousButton.Y - 1), Game1.textColor);
        b.DrawString(Game1.dialogueFont, "›", new Vector2(NextButton.X + 12, NextButton.Y - 1), Game1.textColor);
        string weaponName = choices.Count == 0 ? "没有读取到近战武器" : choices[selected].Name + "  (W)" + choices[selected].Id;
        b.DrawString(Game1.dialogueFont, weaponName, new Vector2(xPositionOnScreen + 340, yPositionOnScreen + 105), Game1.textColor);

        for (int i = 0; i < labels.Length; i++)
        {
            int rowY = yPositionOnScreen + 160 + i * RowHeight;
            b.DrawString(Game1.smallFont, labels[i], new Vector2(xPositionOnScreen + 70, rowY + 6), Game1.textColor);
            IClickableMenu.drawTextureBox(b, xPositionOnScreen + 570, rowY, 38, 34, Color.White);
            IClickableMenu.drawTextureBox(b, xPositionOnScreen + 720, rowY, 38, 34, Color.White);
            b.DrawString(Game1.dialogueFont, "−", new Vector2(xPositionOnScreen + 579, rowY - 1), Game1.textColor);
            b.DrawString(Game1.dialogueFont, "+", new Vector2(xPositionOnScreen + 730, rowY - 1), Game1.textColor);
            string value = i == 1 ? (values[i] >= 0 ? "+" : "") + values[i] : values[i].ToString();
            b.DrawString(Game1.dialogueFont, value, new Vector2(xPositionOnScreen + 640, rowY + 2), Game1.textColor);
        }

        b.DrawString(Game1.smallFont, "暴击率/威力每点增加 2%；重量每点改变 0.1 击退。", new Vector2(xPositionOnScreen + 70, yPositionOnScreen + 590), Game1.textColor);
        b.DrawString(Game1.smallFont, status, new Vector2(xPositionOnScreen + 70, yPositionOnScreen + 620), Game1.textColor);
        IClickableMenu.drawTextureBox(b, CreateButton.X, CreateButton.Y, CreateButton.Width, CreateButton.Height, Color.White);
        b.DrawString(Game1.dialogueFont, "生成到背包", new Vector2(CreateButton.X + 24, CreateButton.Y + 12), Game1.textColor);
        drawMouse(b);
    }
}
