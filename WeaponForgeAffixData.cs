using System.Text.Json;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using HarmonyLib;
using StardewValley;
using StardewValley.Tools;

namespace CJBWeaponForgeExtension;

/// <summary>
/// Keeps the vanilla weapon stats as a snapshot and stores forge bonuses independently.
/// The live vanilla fields still receive the bonuses for combat compatibility.
/// </summary>
internal sealed class WeaponForgeAffixData
{
    public const string ModDataKey = "finewxx.CJBWeaponForgeExtension/affixes";

    public int BaseMinDamage { get; set; }
    public int BaseMaxDamage { get; set; }
    public int BaseSpeed { get; set; }
    public float BaseKnockback { get; set; }
    public int BaseDefense { get; set; }
    public int BasePrecision { get; set; }
    public int BaseArea { get; set; }
    public float BaseCritChance { get; set; }
    public float BaseCritPower { get; set; }

    public int Speed { get; set; }
    public int Weight { get; set; }
    public int Defense { get; set; }
    public int Precision { get; set; }
    public int Area { get; set; }
    public int CritChance { get; set; }
    public int CritPower { get; set; }
    public int MinDamage { get; set; }
    public int MaxDamage { get; set; }

    public static WeaponForgeAffixData? Read(MeleeWeapon weapon)
    {
        if (!weapon.modData.TryGetValue(ModDataKey, out string? json))
            return null;
        try { return JsonSerializer.Deserialize<WeaponForgeAffixData>(json); }
        catch (Exception) { return null; }
    }

    public static void Apply(MeleeWeapon weapon, WeaponForgeAffixData affix)
    {
        if (weapon.modData.ContainsKey(ModDataKey))
            throw new InvalidOperationException("Forge affixes have already been applied to this weapon.");

        // Snapshot every vanilla value before adding any bonus. These snapshots are
        // never re-applied on load, so the persisted weapon cannot accumulate bonuses.
        affix.BaseMinDamage = weapon.minDamage.Value;
        affix.BaseMaxDamage = weapon.maxDamage.Value;
        affix.BaseSpeed = weapon.speed.Value;
        affix.BaseKnockback = weapon.knockback.Value;
        affix.BaseDefense = weapon.addedDefense.Value;
        affix.BasePrecision = weapon.addedPrecision.Value;
        affix.BaseArea = weapon.addedAreaOfEffect.Value;
        affix.BaseCritChance = weapon.critChance.Value;
        affix.BaseCritPower = weapon.critMultiplier.Value;

        weapon.modData[ModDataKey] = JsonSerializer.Serialize(affix);

        // Add to the effective vanilla stats once. The separate snapshot above
        // lets the tooltip render the original stat and the added affix on separate rows.
        weapon.minDamage.Value += affix.MinDamage;
        weapon.maxDamage.Value += affix.MaxDamage;
        weapon.speed.Value += affix.Speed;
        weapon.knockback.Value = Math.Max(0f, weapon.knockback.Value + affix.Weight / 10f);
        weapon.addedDefense.Value += affix.Defense;
        weapon.addedPrecision.Value += affix.Precision;
        weapon.addedAreaOfEffect.Value += affix.Area;
        weapon.critChance.Value = Math.Clamp(weapon.critChance.Value + affix.CritChance * 0.02f, 0f, 1f);
        weapon.critMultiplier.Value = Math.Max(0f, weapon.critMultiplier.Value + affix.CritPower * 0.02f);
    }

    public int TooltipRowCount =>
        (Speed != 0 ? 1 : 0) + (Weight != 0 ? 1 : 0) + (Defense != 0 ? 1 : 0) +
        (Precision != 0 ? 1 : 0) + (Area != 0 ? 1 : 0) + (CritChance != 0 ? 1 : 0) +
        (CritPower != 0 ? 1 : 0) + (MinDamage != 0 || MaxDamage != 0 ? 1 : 0);

    public IEnumerable<string> GetAffixTooltipLines()
    {
        if (MinDamage != 0 || MaxDamage != 0)
            yield return Game1.content.LoadString("Strings\\StringsFromCSFiles:MeleeWeapon.cs.14132", MinDamage, MaxDamage);
        if (Speed != 0)
            yield return Game1.content.LoadString("Strings\\StringsFromCSFiles:MeleeWeapon.cs.14134", Speed > 0 ? "+" : "-", Math.Abs(Speed));
        if (Area != 0)
            yield return Game1.content.LoadString("Strings\\StringsFromCSFiles:MeleeWeapon.cs.14136", Area);
        if (Precision != 0)
            yield return Game1.content.LoadString("Strings\\StringsFromCSFiles:MeleeWeapon.cs.14138", Precision);
        if (Defense != 0)
            yield return Game1.content.LoadString("Strings\\StringsFromCSFiles:MeleeWeapon.cs.14140", Defense);
        if (CritChance != 0)
            yield return Game1.content.LoadString("Strings\\StringsFromCSFiles:MeleeWeapon.cs.14142", CritChance);
        if (CritPower != 0)
            yield return Game1.content.LoadString("Strings\\StringsFromCSFiles:MeleeWeapon.cs.14144", CritPower);
        if (Weight != 0)
        {
            string sign = Weight > 0 ? "+" : "-";
            yield return Game1.content.LoadString("Strings\\StringsFromCSFiles:MeleeWeapon.cs.14140", sign, Math.Abs(Weight));
        }
    }
}

internal static class WeaponForgeAffixPatches
{
    private sealed class TooltipState
    {
        public int MinDamage, MaxDamage, Speed, Defense, Precision, Area;
        public float Knockback, CritChance, CritPower;
    }

    internal static void Apply(Harmony harmony)
    {
        var draw = AccessTools.Method(typeof(MeleeWeapon), "drawTooltip");
        var categories = AccessTools.Method(typeof(MeleeWeapon), "getNumberOfDescriptionCategories");
        if (draw is null || categories is null)
            throw new MissingMethodException("Could not find vanilla melee weapon tooltip methods.");

        harmony.Patch(draw,
            prefix: new HarmonyMethod(typeof(WeaponForgeAffixPatches), nameof(BeforeDrawTooltip)),
            postfix: new HarmonyMethod(typeof(WeaponForgeAffixPatches), nameof(AfterDrawTooltip)));
        harmony.Patch(categories, postfix: new HarmonyMethod(
            typeof(WeaponForgeAffixPatches), nameof(AfterGetNumberOfDescriptionCategories)));
    }

    private static void BeforeDrawTooltip(MeleeWeapon __instance, out TooltipState? __state)
    {
        __state = null;
        var affix = WeaponForgeAffixData.Read(__instance);
        if (affix is null)
            return;

        __state = new TooltipState
        {
            MinDamage = __instance.minDamage.Value,
            MaxDamage = __instance.maxDamage.Value,
            Speed = __instance.speed.Value,
            Knockback = __instance.knockback.Value,
            Defense = __instance.addedDefense.Value,
            Precision = __instance.addedPrecision.Value,
            Area = __instance.addedAreaOfEffect.Value,
            CritChance = __instance.critChance.Value,
            CritPower = __instance.critMultiplier.Value
        };

        // Let the game's own renderer draw only the original white-board stats.
        __instance.minDamage.Value = affix.BaseMinDamage;
        __instance.maxDamage.Value = affix.BaseMaxDamage;
        __instance.speed.Value = affix.BaseSpeed;
        __instance.knockback.Value = affix.BaseKnockback;
        __instance.addedDefense.Value = affix.BaseDefense;
        __instance.addedPrecision.Value = affix.BasePrecision;
        __instance.addedAreaOfEffect.Value = affix.BaseArea;
        __instance.critChance.Value = affix.BaseCritChance;
        __instance.critMultiplier.Value = affix.BaseCritPower;
    }

    private static void AfterDrawTooltip(
        MeleeWeapon __instance, SpriteBatch spriteBatch, ref int x, ref int y,
        SpriteFont font, float alpha, System.Text.StringBuilder overrideText,
        TooltipState? __state)
    {
        if (__state is null)
            return;

        try
        {
            var affix = WeaponForgeAffixData.Read(__instance);
            if (affix is null || affix.TooltipRowCount == 0 || __instance.isScythe())
                return;

            DrawAffixRows(spriteBatch, ref x, ref y, font, alpha, __instance, affix);
        }
        finally
        {
            // Restore effective combat values immediately after rendering.
            __instance.minDamage.Value = __state.MinDamage;
            __instance.maxDamage.Value = __state.MaxDamage;
            __instance.speed.Value = __state.Speed;
            __instance.knockback.Value = __state.Knockback;
            __instance.addedDefense.Value = __state.Defense;
            __instance.addedPrecision.Value = __state.Precision;
            __instance.addedAreaOfEffect.Value = __state.Area;
            __instance.critChance.Value = __state.CritChance;
            __instance.critMultiplier.Value = __state.CritPower;
        }
    }

    private static void DrawAffixRows(
        SpriteBatch b, ref int x, ref int y, SpriteFont font, float alpha,
        MeleeWeapon weapon, WeaponForgeAffixData a)
    {
        if (a.MinDamage != 0 || a.MaxDamage != 0)
            DrawRow(b, ref y, x, font, alpha, new Rectangle(120, 428, 10, 10),
                Game1.content.LoadString("Strings\\\\UI:ItemHover_Damage",
                    (a.MinDamage > 0 ? "+" : "") + a.MinDamage, (a.MaxDamage > 0 ? "+" : "") + a.MaxDamage));

        if (a.Speed != 0)
        {
            int shown = a.Speed / 2;
            DrawRow(b, ref y, x, font, alpha, new Rectangle(130, 428, 10, 10),
                Game1.content.LoadString("Strings\\\\UI:ItemHover_Speed",
                    (shown > 0 ? "+" : "") + shown));
        }
        if (a.Defense != 0)
            DrawRow(b, ref y, x, font, alpha, new Rectangle(110, 428, 10, 10),
                Game1.content.LoadString("Strings\\\\UI:ItemHover_DefenseBonus", a.Defense));

        if (a.CritChance != 0)
            DrawRow(b, ref y, x, font, alpha, new Rectangle(40, 428, 10, 10),
                Game1.content.LoadString("Strings\\\\UI:ItemHover_CritChanceBonus", a.CritChance));

        if (a.CritPower != 0)
            DrawRow(b, ref y, x, font, alpha, new Rectangle(160, 428, 10, 10),
                Game1.content.LoadString("Strings\\\\UI:ItemHover_CritPowerBonus", a.CritPower));

        if (a.Weight != 0)
        {
            string signed = (a.Weight > 0 ? "+" : "-") + Math.Abs(a.Weight);
            DrawRow(b, ref y, x, font, alpha, new Rectangle(70, 428, 10, 10),
                Game1.content.LoadString("Strings\\\\UI:ItemHover_Weight", signed));
        }

        // Vanilla doesn't draw area/precision rows in MeleeWeapon.drawTooltip.
        // Use the game's small secondary-affix marker so these configured values
        // remain visible without pretending they are a vanilla weapon stat icon.
        if (a.Area != 0)
            DrawAffixMarkerRow(b, ref y, x, font, alpha, "攻击范围 +" + a.Area);
        if (a.Precision != 0)
            DrawAffixMarkerRow(b, ref y, x, font, alpha, "精准 +" + a.Precision);
    }

    private static void DrawRow(SpriteBatch b, ref int y, int x, SpriteFont font,
        float alpha, Rectangle icon, string text)
    {
        Utility.drawWithShadow(b, Game1.mouseCursors,
            new Vector2(x + 16 + 4, y + 16 + 4), icon, Color.White, 0f,
            Vector2.Zero, 4f, flipped: false, 1f);
        Utility.drawTextWithShadow(b, text, font,
            new Vector2(x + 16 + 52, y + 16 + 12), Game1.textColor * 0.9f * alpha);
        y += (int)Math.Max(font.MeasureString("TT").Y, 48f);
    }

    private static void DrawAffixMarkerRow(SpriteBatch b, ref int y, int x,
        SpriteFont font, float alpha, string text)
    {
        Utility.drawWithShadow(b, Game1.mouseCursors_1_6,
            new Vector2(x + 16 + 4, y + 16 + 4), new Rectangle(502, 430, 10, 10),
            Color.White, 0f, Vector2.Zero, 4f, flipped: false, 1f);
        Utility.drawTextWithShadow(b, text, font,
            new Vector2(x + 16 + 52, y + 16 + 12), new Color(120, 50, 100) * 0.9f * alpha);
        y += (int)Math.Max(font.MeasureString("TT").Y, 48f);
    }

    private static void AfterGetNumberOfDescriptionCategories(MeleeWeapon __instance, ref int __result)
    {
        var affix = WeaponForgeAffixData.Read(__instance);
        if (affix is not null)
        {
            float typeDefault = __instance.defaultKnockBackForThisType(__instance.type.Value);
            int finalCategories = CountVanillaCategories(
                __instance.type.Value, __instance.speed.Value, __instance.addedDefense.Value,
                __instance.critChance.Value, __instance.critMultiplier.Value,
                __instance.knockback.Value, typeDefault);
            int baseCategories = CountVanillaCategories(
                __instance.type.Value, affix.BaseSpeed, affix.BaseDefense,
                affix.BaseCritChance, affix.BaseCritPower, affix.BaseKnockback, typeDefault);
            __result += baseCategories - finalCategories + affix.TooltipRowCount;
        }
    }

    private static int CountVanillaCategories(
        int weaponType, int speed, int defense, float critChance,
        float critPower, float knockback, float typeDefault)
    {
        int count = 1;
        if (speed != (weaponType == 2 ? -8 : 0)) count++;
        if (defense > 0) count++;
        float effectiveCritChance = critChance;
        if (weaponType == 1)
        {
            effectiveCritChance += 0.005f;
            effectiveCritChance *= 1.12f;
        }
        if (effectiveCritChance / 0.02f >= 1.100000023841858f) count++;
        if ((critPower - 3f) / 0.02f >= 1f) count++;
        if (knockback != typeDefault) count++;
        return count;
    }
}
