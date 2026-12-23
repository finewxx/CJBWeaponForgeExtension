using System.Text.Json;
using HarmonyLib;
using StardewValley;
using StardewValley.Tools;

namespace CJBWeaponForgeExtension;

/// <summary>
/// Stores forge affixes separately from the vanilla weapon data.
/// Effective values are applied once to the fresh weapon instance; the original
/// values are retained here so the tooltip can show the base stat and the new
/// affix as two distinct lines.
/// </summary>
internal sealed class WeaponForgeAffixData
{
    public const string ModDataKey = "finewxx.CJBWeaponForgeExtension/affixes";

    public float BaseKnockback { get; set; }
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
        catch (Exception)
        {
            return null;
        }
    }

    public static void Apply(MeleeWeapon weapon, WeaponForgeAffixData affix)
    {
        // Applying twice would duplicate every bonus. Generated weapons are fresh;
        // fail loudly if another code path tries to apply the same record again.
        if (weapon.modData.ContainsKey(ModDataKey))
            throw new InvalidOperationException("Forge affixes have already been applied to this weapon.");

        affix.BaseKnockback = weapon.knockback.Value;
        weapon.modData[ModDataKey] = JsonSerializer.Serialize(affix);

        // Keep the existing game combat pipeline, but retain a separate source
        // record and original knockback for accurate split tooltip rendering.
        weapon.speed.Value += affix.Speed;
        weapon.knockback.Value = Math.Max(0f, weapon.knockback.Value + affix.Weight / 10f);
        weapon.addedDefense.Value += affix.Defense;
        weapon.addedPrecision.Value += affix.Precision;
        weapon.addedAreaOfEffect.Value += affix.Area;
        weapon.critChance.Value = Math.Clamp(weapon.critChance.Value + affix.CritChance * 0.02f, 0f, 1f);
        weapon.critMultiplier.Value = Math.Max(0f, weapon.critMultiplier.Value + affix.CritPower * 0.02f);
        weapon.minDamage.Value += affix.MinDamage;
        weapon.maxDamage.Value += affix.MaxDamage;
    }

    public string ToTooltipLines()
    {
        var lines = new List<string>();
        Add(lines, "洗练速度", Speed);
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
    private const string KnockbackTextKey = "Strings\\StringsFromCSFiles:MeleeWeapon.cs.14140";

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
        if (affix is null)
            return;

        // The vanilla description displays the final knockback against the
        // weapon-type default. Replace that merged row with the original base
        // row plus the actual added/removed affix row.
        float typeDefault = __instance.defaultKnockBackForThisType(__instance.type.Value);
        float finalKnockback = __instance.knockback.Value;
        // Match the vanilla formatter exactly for the merged row before replacing it.
        float mergedDelta = finalKnockback - typeDefault;
        int mergedAmount = (int)Math.Ceiling(Math.Abs(mergedDelta) * 10f);
        string mergedSign = finalKnockback > typeDefault ? "+" : "";
        string mergedLine = mergedAmount == 0 ? "" : Game1.content.LoadString(KnockbackTextKey, mergedSign, mergedAmount);
        if (!string.IsNullOrEmpty(mergedLine))
        {
            __result = __result.Replace(mergedLine + Environment.NewLine, "")
                               .Replace(mergedLine + "\n", "");
        }

        string baseLine = FormatKnockbackLine(affix.BaseKnockback - typeDefault);
        string affixLine = affix.Weight == 0 ? "" : FormatKnockbackLine(affix.Weight / 10f, forceSign: true);

        if (!string.IsNullOrEmpty(baseLine))
            __result += baseLine + Environment.NewLine;
        if (!string.IsNullOrEmpty(affixLine))
            __result += affixLine + Environment.NewLine;

        __result += affix.ToTooltipLines();
    }

    private static string FormatKnockbackLine(float delta, bool forceSign = false)
    {
        int amount = (int)Math.Ceiling(Math.Abs(delta) * 10f);
        if (amount == 0)
            return "";

        string sign = delta < 0f ? "-" : (delta > 0f || forceSign ? "+" : "");
        return Game1.content.LoadString(KnockbackTextKey, sign, amount);
    }
}
