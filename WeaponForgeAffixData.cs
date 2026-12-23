using System.Text.Json;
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
    internal static void Apply(Harmony harmony)
    {
        var description = AccessTools.Method(typeof(MeleeWeapon), "getDescription");
        var categories = AccessTools.Method(typeof(MeleeWeapon), "getNumberOfDescriptionCategories");
        if (description is null || categories is null)
            throw new MissingMethodException("Could not find vanilla melee weapon tooltip methods.");

        harmony.Patch(description, postfix: new HarmonyMethod(
            typeof(WeaponForgeAffixPatches), nameof(AfterGetDescription)));
        harmony.Patch(categories, postfix: new HarmonyMethod(
            typeof(WeaponForgeAffixPatches), nameof(AfterGetNumberOfDescriptionCategories)));
    }

    private static void AfterGetDescription(MeleeWeapon __instance, ref string __result)
    {
        var affix = WeaponForgeAffixData.Read(__instance);
        if (affix is null || affix.TooltipRowCount == 0)
            return;

        // Remove the merged vanilla stat rows, then restore the original rows.
        // This preserves the vanilla localized labels and ordering while ensuring
        // the added forge rows remain visually separate.
        RemoveLine(ref __result, Game1.content.LoadString(
            "Strings\\StringsFromCSFiles:MeleeWeapon.cs.14132", __instance.minDamage.Value, __instance.maxDamage.Value));
        RemoveLine(ref __result, Game1.content.LoadString(
            "Strings\\StringsFromCSFiles:MeleeWeapon.cs.14134",
            __instance.speed.Value > 0 ? "+" : "-", Math.Abs(__instance.speed.Value)));
        RemoveLine(ref __result, Game1.content.LoadString(
            "Strings\\StringsFromCSFiles:MeleeWeapon.cs.14136", __instance.addedAreaOfEffect.Value));
        RemoveLine(ref __result, Game1.content.LoadString(
            "Strings\\StringsFromCSFiles:MeleeWeapon.cs.14138", __instance.addedPrecision.Value));
        RemoveLine(ref __result, Game1.content.LoadString(
            "Strings\\StringsFromCSFiles:MeleeWeapon.cs.14140", __instance.addedDefense.Value));
        RemoveLine(ref __result, Game1.content.LoadString(
            "Strings\\StringsFromCSFiles:MeleeWeapon.cs.14142",
            (int)(Math.Max(0f, __instance.critChance.Value) / 0.02f)));
        RemoveLine(ref __result, Game1.content.LoadString(
            "Strings\\StringsFromCSFiles:MeleeWeapon.cs.14144",
            (int)((__instance.critMultiplier.Value - 3f) / 0.02f)));

        float typeDefault = __instance.defaultKnockBackForThisType(__instance.type.Value);
        float finalDelta = __instance.knockback.Value - typeDefault;
        if (finalDelta != 0f)
        {
            string sign = finalDelta > 0f ? "+" : "";
            RemoveLine(ref __result, Game1.content.LoadString(
                "Strings\\StringsFromCSFiles:MeleeWeapon.cs.14140", sign,
                (int)Math.Ceiling(Math.Abs(finalDelta) * 10f)));
        }

        __result += Game1.content.LoadString(
            "Strings\\StringsFromCSFiles:MeleeWeapon.cs.14132", affix.BaseMinDamage, affix.BaseMaxDamage) + Environment.NewLine;

        if (affix.BaseSpeed != 0)
            __result += Game1.content.LoadString("Strings\\StringsFromCSFiles:MeleeWeapon.cs.14134",
                affix.BaseSpeed > 0 ? "+" : "-", Math.Abs(affix.BaseSpeed)) + Environment.NewLine;
        if (affix.BaseArea > 0)
            __result += Game1.content.LoadString("Strings\\StringsFromCSFiles:MeleeWeapon.cs.14136", affix.BaseArea) + Environment.NewLine;
        if (affix.BasePrecision > 0)
            __result += Game1.content.LoadString("Strings\\StringsFromCSFiles:MeleeWeapon.cs.14138", affix.BasePrecision) + Environment.NewLine;
        if (affix.BaseDefense > 0)
            __result += Game1.content.LoadString("Strings\\StringsFromCSFiles:MeleeWeapon.cs.14140", affix.BaseDefense) + Environment.NewLine;
        if (affix.BaseCritChance / 0.02f >= 2f)
            __result += Game1.content.LoadString("Strings\\StringsFromCSFiles:MeleeWeapon.cs.14142",
                (int)(affix.BaseCritChance / 0.02f)) + Environment.NewLine;
        if ((affix.BaseCritPower - 3f) / 0.02f >= 1f)
            __result += Game1.content.LoadString("Strings\\StringsFromCSFiles:MeleeWeapon.cs.14144",
                (int)((affix.BaseCritPower - 3f) / 0.02f)) + Environment.NewLine;

        float baseKnockbackDelta = affix.BaseKnockback - typeDefault;
        if (baseKnockbackDelta != 0f)
            __result += FormatKnockback(baseKnockbackDelta) + Environment.NewLine;

        foreach (string line in affix.GetAffixTooltipLines())
            __result += line + Environment.NewLine;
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

    // Mirrors vanilla MeleeWeapon.getNumberOfDescriptionCategories().
    // It is not a count of description text rows: area and precision are
    // intentionally omitted by the game's own method.
    private static int CountVanillaCategories(
        int weaponType, int speed, int defense, float critChance,
        float critPower, float knockback, float typeDefault)
    {
        int count = 1;
        if (speed != (weaponType == 2 ? -8 : 0))
            count++;
        if (defense > 0)
            count++;

        float effectiveCritChance = critChance;
        if (weaponType == 1)
        {
            effectiveCritChance += 0.005f;
            effectiveCritChance *= 1.12f;
        }
        if (effectiveCritChance / 0.02f >= 1.100000023841858f)
            count++;
        if ((critPower - 3f) / 0.02f >= 1f)
            count++;
        if (knockback != typeDefault)
            count++;

        // The DiamondEnchantment category is unchanged, so it cancels
        // when comparing the original and modified category counts.
        return count;
    }

    private static void RemoveLine(ref string text, string line)
    {
        if (string.IsNullOrEmpty(line))
            return;
        text = text.Replace(line + Environment.NewLine, "", StringComparison.Ordinal)
                   .Replace(line + "\n", "", StringComparison.Ordinal);
    }

    private static string FormatKnockback(float delta)
    {
        string sign = delta > 0f ? "+" : "-";
        return Game1.content.LoadString(
            "Strings\\StringsFromCSFiles:MeleeWeapon.cs.14140", sign,
            (int)Math.Ceiling(Math.Abs(delta) * 10f));
    }

}
