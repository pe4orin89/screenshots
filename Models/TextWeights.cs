namespace Screenshots.Models;

internal static class TextWeights
{
    internal const int Regular = 400;
    internal const int Medium = 500;
    internal const int SemiBold = 600;
    internal const int Bold = 700;

    internal static int? Override(int weight) => weight is Medium or SemiBold ? weight : null;

    internal static int Resolve(bool bold, int? weight) =>
        Override(weight.GetValueOrDefault()) ?? (bold ? Bold : Regular);

    internal static string Label(int weight) => L.T(weight switch
    {
        Medium => "Средний",
        SemiBold => "Полужирный",
        Bold => "Жирный",
        _ => "Обычный"
    });
}
