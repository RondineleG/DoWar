namespace DoWar.Ui.Components;

internal static class GamePalette
{
    internal static string Color(int id) => id switch
    {
        0 => "#e2ae60",
        1 => "#69beb6",
        2 => "#de8375",
        3 => "#ac96d2",
        4 => "#7fb069",
        _ => "#6f9fd8"
    };

    internal static string Shape(int id) => id switch
    {
        0 => "◆",
        1 => "●",
        2 => "▲",
        3 => "■",
        4 => "★",
        _ => "✚"
    };
}
