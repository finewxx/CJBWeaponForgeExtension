using System.Text.Json;
using HarmonyLib;
using StardewValley.Tools;

namespace CJBWeaponForgeExtension;

/// <summary>
/// Stores the forge roll independently from the weapon's vanilla data.
/// The effective vanilla fields are adjusted additively so the game combat
/// code uses the affix, while this record preserves its separate identity.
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
        catch
        {
            return null;
        }
    }

    public static void Apply(MeleeWeapon weapon, WeaponForgeAffixData affix)
    {
        // Keep the affix separately, and add its effects to the original weapon values.
        weapon.speed.Value += affix.Speed;
        weapon.knockback.Value = Math.Max(0f, weapon.knockback.Value + affix.Weight / 10f);
        weapon.addedDefense.Value += affix.Defense;
        weapon.addedPrecision.Value += affix.Precision;
        weapon.addedAreaOfEffect.Value += affix.Area;
        weapon.critChance.Value = Math.Clamp(weapon.critChance.Value + affix.CritChance * 0.02f, 0f, 1f);
        weapon.critMultiplier.Value = Math.Max(0f, weapon.critMultiplier.Value + affix.CritPower * 0.02f);
        weapon.minDamage.Value += affix.MinDamage;
        weapon.maxDamage.Value += affix.MaxDamage;

        weapon.modData[ModDataKey] = JsonSerializer.Serialize(affix);
    }

    public string ToTooltipLines()
    {
        var lines = new List<string>();
        Add(lines, "洗练速度", Speed);
        Add(lines, "洗练重量", Weight);
        Add(lines, "洗练防御", Defense);
        Add(lines, "洗练精准", Precision);
        Add(lines, "洗练攻击范围", Area);
        Add(lines, "洗练暴击率", CritChance);
        Add(lines, "洗练暴击威力", CritPower);
        Add(lines, "洗练最低伤害", MinDamage);
        Add(lines, "洗练最高伤害", MaxDamage);
        return lines.Count == 0 ? "" : "\n\n【额外洗练词条】\n" + string.Join("\n", lines);
    }

    private static void Add(List<string> lines, string name, int value)
    {
        if (value != 0)
            lines.Add($"{name}：{(value > 0 ? "+" : "")}{value}");
    }
}

internal static class WeaponForgeAffixPatches
{
    internal static void Apply(Harmony harmony)
    {
        var method = AccessTools.Method(typeof(MeleeWeapon), "getDescription");
        if (method is null)
            throw new MissingMethodException(typeof(MeleeWeapon).FullName, "getDescription");

        harmony.Patch(method, postfix: new HarmonyMethod(
            typeof(WeaponForgeAffixPatches), nameof(AfterGetDescription)));
    }

    private static void AfterGetDescription(MeleeWeapon __instance, ref string __result)
    {
        var affix = WeaponForgeAffixData.Read(__instance);
        if (affix is not null)
            __result += affix.ToTooltipLines();
    }
}
