using System.Text.Json;
using HarmonyLib;
using StardewValley.Tools;

namespace CJBWeaponForgeExtension;

/// <summary>
/// Stores the configured affix values and applies them to the vanilla weapon fields.
/// The vanilla game remains responsible for displaying and using those fields.
/// </summary>
internal sealed class WeaponForgeAffixData
{
    public const string ModDataKey = "finewxx.CJBWeaponForgeExtension/affixes";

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

        try
        {
            return JsonSerializer.Deserialize<WeaponForgeAffixData>(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static void Apply(MeleeWeapon weapon, WeaponForgeAffixData affix)
    {
        if (weapon.modData.ContainsKey(ModDataKey))
            throw new InvalidOperationException("Forge affixes have already been applied to this weapon.");

        ApplyBonuses(weapon, affix);
        weapon.modData[ModDataKey] = JsonSerializer.Serialize(affix);
    }

    internal static void ApplyBonuses(MeleeWeapon weapon, WeaponForgeAffixData affix)
    {
        weapon.minDamage.Value += affix.MinDamage;
        weapon.maxDamage.Value += affix.MaxDamage;
        weapon.speed.Value += affix.Speed;

        // Vanilla knockback is a multiplier-like stat; 0.1 internal knockback
        // equals one displayed weight point in Stardew Valley 1.6.
        weapon.knockback.Value = Math.Max(0f, weapon.knockback.Value + affix.Weight / 10f);

        weapon.addedDefense.Value += affix.Defense;
        weapon.addedPrecision.Value += affix.Precision;
        weapon.addedAreaOfEffect.Value += affix.Area;
        weapon.critChance.Value = Math.Clamp(weapon.critChance.Value + affix.CritChance * 0.02f, 0f, 1f);
        weapon.critMultiplier.Value = Math.Max(0f, weapon.critMultiplier.Value + affix.CritPower * 0.02f);
    }
}

/// <summary>
/// Vanilla RecalculateAppliedForges reloads the weapon's base Data/Weapons values.
/// Reapply this mod's saved bonus after that reset so forging an affixed weapon
/// doesn't silently erase its added stats.
/// </summary>
internal static class WeaponForgeAffixPatches
{
    internal static void Apply(Harmony harmony)
    {
        var method = AccessTools.Method(typeof(MeleeWeapon), nameof(MeleeWeapon.RecalculateAppliedForges));
        if (method is null)
            throw new MissingMethodException("Could not find MeleeWeapon.RecalculateAppliedForges.");

        harmony.Patch(
            method,
            prefix: new HarmonyMethod(typeof(WeaponForgeAffixPatches), nameof(BeforeRecalculate)),
            postfix: new HarmonyMethod(typeof(WeaponForgeAffixPatches), nameof(AfterRecalculate))
        );
    }

    private static void BeforeRecalculate(MeleeWeapon __instance, bool force, out bool __state)
    {
        // The vanilla method returns without resetting anything in this case.
        __state = force || __instance.enchantments.Count > 0;
    }

    private static void AfterRecalculate(MeleeWeapon __instance, bool __state)
    {
        if (!__state)
            return;

        WeaponForgeAffixData? affix = WeaponForgeAffixData.Read(__instance);
        if (affix is not null)
            WeaponForgeAffixData.ApplyBonuses(__instance, affix);
    }
}
