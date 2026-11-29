using System.Collections.Generic;
using System.Numerics;
using Dalamud.Game.Config;
using Lumina.Excel.Sheets;
using PartyIconsEvolved.Configuration;
using PartyIconsEvolved.Roles;

namespace PartyIconsEvolved.Game;

/// <summary>
/// Role colours as RGB, for anything the plugin draws itself: the game's default UI colour of each role (in the
/// player's colour theme), or the custom colour from the settings.
/// </summary>
internal sealed class RoleColors
{
    private readonly PluginConfiguration config;
    private readonly Dictionary<RoleCategory, Vector4> defaults = new();

    public RoleColors(PluginConfiguration config)
    {
        this.config = config;

        var theme = Service.GameConfig.TryGet(SystemConfigOption.ColorThemeType, out uint themeValue) ? themeValue : 0;
        var colors = Service.DataManager.GetExcelSheet<UIColor>();
        foreach (var category in RoleExtensions.AllCategories) {
            defaults[category] = colors.GetRowOrDefault(category.DefaultUiColor()) is { } row
                ? FromRgba(theme switch
                {
                    1 => row.Light,
                    2 => row.ClassicFF,
                    3 => row.ClearBlue,
                    _ => row.Dark,
                })
                : Vector4.One;
        }
    }

    public Vector4 Default(RoleCategory category) => defaults.GetValueOrDefault(category, Vector4.One);

    /// <summary>The colour in use: the custom one if set, otherwise the default.</summary>
    public Vector4 Get(RoleCategory category) => config.GetRoleColor(category) ?? Default(category);

    private static Vector4 FromRgba(uint rgba) => new(
        ((rgba >> 24) & 0xFF) / 255f,
        ((rgba >> 16) & 0xFF) / 255f,
        ((rgba >> 8) & 0xFF) / 255f,
        1f);
}
