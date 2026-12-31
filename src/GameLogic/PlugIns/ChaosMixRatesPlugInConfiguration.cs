// <copyright file="ChaosMixRatesPlugInConfiguration.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.GameLogic.PlugIns;

using System.ComponentModel.DataAnnotations;

/// <summary>
/// Configuration for the <see cref="ChaosMixRatesPlugIn"/>.
/// </summary>
/// <remarks>
/// The default values are the rates which apply when the plugin isn't active, rounded to two decimals.
/// </remarks>
public class ChaosMixRatesPlugInConfiguration
{
    /// <summary>
    /// Gets or sets the chance in percent that chaos weapons get luck, before the success rate bonus.
    /// </summary>
    [Range(0, 100)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_ChaosWeaponLuckChance_Name), Description = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_ChaosWeaponLuckChance_Description))]
    public double ChaosWeaponLuckChance { get; set; } = 5;

    /// <summary>
    /// Gets or sets the chance in percent that chaos weapons get their skill, before the success rate bonus.
    /// </summary>
    [Range(0, 100)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_ChaosWeaponSkillChance_Name), Description = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_ChaosWeaponSkillChance_Description))]
    public double ChaosWeaponSkillChance { get; set; } = 7;

    /// <summary>
    /// Gets or sets the chance in percent that chaos weapons get the item option +4.
    /// </summary>
    [Range(0, 100)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_ChaosWeaponOption4Chance_Name), Description = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_ChaosWeaponOption4Chance_Description))]
    public double ChaosWeaponOption4Chance { get; set; } = 4.33;

    /// <summary>
    /// Gets or sets the chance in percent that chaos weapons get the item option +8.
    /// </summary>
    [Range(0, 100)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_ChaosWeaponOption8Chance_Name), Description = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_ChaosWeaponOption8Chance_Description))]
    public double ChaosWeaponOption8Chance { get; set; } = 3;

    /// <summary>
    /// Gets or sets the chance in percent that chaos weapons get the item option +12.
    /// </summary>
    [Range(0, 100)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_ChaosWeaponOption12Chance_Name), Description = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_ChaosWeaponOption12Chance_Description))]
    public double ChaosWeaponOption12Chance { get; set; } = 1.67;

    /// <summary>
    /// Gets or sets the percentage points which a success rate of 100 % adds to luck, to the skill, and to the sum of the three option chances of chaos weapons.
    /// </summary>
    [Range(0, 100)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_ChaosWeaponSuccessRateBonus_Name), Description = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_ChaosWeaponSuccessRateBonus_Description))]
    public double ChaosWeaponSuccessRateBonus { get; set; } = 20;

    /// <summary>
    /// Gets or sets the chance in percent that first level wings get luck, before the success rate bonus.
    /// </summary>
    [Range(0, 100)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_FirstWingsLuckChance_Name), Description = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_FirstWingsLuckChance_Description))]
    public double FirstWingsLuckChance { get; set; } = 5;

    /// <summary>
    /// Gets or sets the chance in percent that 1st level wings get the item option +4.
    /// </summary>
    [Range(0, 100)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_FirstWingsOption4Chance_Name), Description = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_FirstWingsOption4Chance_Description))]
    public double FirstWingsOption4Chance { get; set; } = 4.33;

    /// <summary>
    /// Gets or sets the chance in percent that 1st level wings get the item option +8.
    /// </summary>
    [Range(0, 100)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_FirstWingsOption8Chance_Name), Description = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_FirstWingsOption8Chance_Description))]
    public double FirstWingsOption8Chance { get; set; } = 3;

    /// <summary>
    /// Gets or sets the chance in percent that 1st level wings get the item option +12.
    /// </summary>
    [Range(0, 100)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_FirstWingsOption12Chance_Name), Description = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_FirstWingsOption12Chance_Description))]
    public double FirstWingsOption12Chance { get; set; } = 1.67;

    /// <summary>
    /// Gets or sets the percentage points which a success rate of 100 % adds to luck and to the sum of the three option chances of first level wings.
    /// </summary>
    [Range(0, 100)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_FirstWingsSuccessRateBonus_Name), Description = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_FirstWingsSuccessRateBonus_Description))]
    public double FirstWingsSuccessRateBonus { get; set; } = 20;

    /// <summary>
    /// Gets or sets the chance in percent that 2nd level wings get the item option +4.
    /// </summary>
    [Range(0, 100)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_SecondWingsOption4Chance_Name), Description = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_SecondWingsOption4Chance_Description))]
    public double SecondWingsOption4Chance { get; set; } = 7;

    /// <summary>
    /// Gets or sets the chance in percent that 2nd level wings get the item option +8.
    /// </summary>
    [Range(0, 100)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_SecondWingsOption8Chance_Name), Description = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_SecondWingsOption8Chance_Description))]
    public double SecondWingsOption8Chance { get; set; } = 3.67;

    /// <summary>
    /// Gets or sets the chance in percent that 2nd level wings get the item option +12.
    /// </summary>
    [Range(0, 100)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_SecondWingsOption12Chance_Name), Description = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_SecondWingsOption12Chance_Description))]
    public double SecondWingsOption12Chance { get; set; } = 1.67;

    /// <summary>
    /// Gets or sets the chance in percent that 3rd level wings get the item option +4.
    /// </summary>
    [Range(0, 100)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_ThirdWingsOption4Chance_Name), Description = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_ThirdWingsOption4Chance_Description))]
    public double ThirdWingsOption4Chance { get; set; } = 3.25;

    /// <summary>
    /// Gets or sets the chance in percent that 3rd level wings get the item option +8.
    /// </summary>
    [Range(0, 100)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_ThirdWingsOption8Chance_Name), Description = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_ThirdWingsOption8Chance_Description))]
    public double ThirdWingsOption8Chance { get; set; } = 1.75;

    /// <summary>
    /// Gets or sets the chance in percent that 3rd level wings get the item option +12.
    /// </summary>
    [Range(0, 100)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_ThirdWingsOption12Chance_Name), Description = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_ThirdWingsOption12Chance_Description))]
    public double ThirdWingsOption12Chance { get; set; } = 1;

    /// <summary>
    /// Gets or sets the chance in percent that a Dinorant gets an option.
    /// </summary>
    [Range(0, 100)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_DinorantOptionChance_Name), Description = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_DinorantOptionChance_Description))]
    public double DinorantOptionChance { get; set; } = 31;

    /// <summary>
    /// Gets or sets the chance in percent that a Dinorant with an option gets another roll for a second one.
    /// </summary>
    [Range(0, 100)]
    [Display(ResourceType = typeof(PlugInResources), Name = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_DinorantSecondOptionChance_Name), Description = nameof(PlugInResources.ChaosMixRatesPlugInConfiguration_DinorantSecondOptionChance_Description))]
    public double DinorantSecondOptionChance { get; set; } = 21;

    /// <summary>
    /// Gets the chances for an item which is created by the chaos weapon mix.
    /// </summary>
    /// <param name="successRate">The success rate of the mix.</param>
    /// <returns>The chances.</returns>
    internal ChaosMixChances GetChaosWeaponChances(byte successRate)
        => new ChaosMixChances(this.ChaosWeaponLuckChance, this.ChaosWeaponSkillChance, this.ChaosWeaponOption4Chance, this.ChaosWeaponOption8Chance, this.ChaosWeaponOption12Chance)
            .WithBonus(this.ChaosWeaponSuccessRateBonus * successRate / 100);

    /// <summary>
    /// Gets the chances for first level wings.
    /// </summary>
    /// <param name="successRate">The success rate of the mix.</param>
    /// <returns>The chances.</returns>
    internal ChaosMixChances GetFirstWingsChances(byte successRate)
        => new ChaosMixChances(this.FirstWingsLuckChance, 0, this.FirstWingsOption4Chance, this.FirstWingsOption8Chance, this.FirstWingsOption12Chance)
            .WithBonus(this.FirstWingsSuccessRateBonus * successRate / 100);

    /// <summary>
    /// Gets the option chances for second level wings. Luck is configured in the settings of the mix.
    /// </summary>
    /// <returns>The chances.</returns>
    internal ChaosMixChances GetSecondWingsChances()
        => new(0, 0, this.SecondWingsOption4Chance, this.SecondWingsOption8Chance, this.SecondWingsOption12Chance);

    /// <summary>
    /// Gets the option chances for third level wings. Luck is configured in the settings of the mix.
    /// </summary>
    /// <returns>The chances.</returns>
    internal ChaosMixChances GetThirdWingsChances()
        => new(0, 0, this.ThirdWingsOption4Chance, this.ThirdWingsOption8Chance, this.ThirdWingsOption12Chance);
}
