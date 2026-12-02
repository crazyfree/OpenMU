// <copyright file="PlugInDisplayNameTest.cs" company="MUnique">
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// </copyright>

namespace MUnique.OpenMU.Tests;

using System.ComponentModel.DataAnnotations;
using System.Reflection;
using MUnique.OpenMU.PlugIns;

/// <summary>
/// Tests that every plugin has a name for the admin panel, which lists, searches and configures plugins by it.
/// </summary>
[TestFixture]
public class PlugInDisplayNameTest
{
    /// <summary>
    /// Gets the assemblies which contain plugins.
    /// </summary>
    private static IEnumerable<Assembly> PlugInAssemblies =>
    [
        typeof(GameLogic.GameContext).Assembly,
        typeof(GameServer.GameServer).Assembly,
        typeof(Persistence.Initialization.DataInitializationBase).Assembly,
        typeof(Network.Connection).Assembly,
    ];

    /// <summary>
    /// Tests that every plugin of the assembly has a <see cref="DisplayAttribute"/> with a name which resolves.
    /// </summary>
    /// <param name="assembly">The assembly.</param>
    [TestCaseSource(nameof(PlugInAssemblies))]
    public void EveryPlugInHasADisplayName(Assembly assembly)
    {
        var withoutName = assembly.DefinedTypes
            .Where(type => type.GetCustomAttribute<PlugInAttribute>() != null)
            .Where(type => string.IsNullOrWhiteSpace(type.GetCustomAttribute<DisplayAttribute>()?.GetName()))
            .Select(type => type.FullName)
            .ToList();

        Assert.That(withoutName, Is.Empty);
    }
}
