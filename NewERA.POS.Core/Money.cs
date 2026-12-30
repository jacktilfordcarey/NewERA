namespace NewERA.POS;

/// <summary>
/// The database stores money as whole pence and percentages as tenths of one percent. Conversions are
/// exact: a value that would have to be rounded is an error rather than silently changed.
/// </summary>
public static class Money
{
    public static long ToPence(decimal pounds) => Exact(pounds * 100m, pounds);

    public static decimal FromPence(long pence) => pence / 100m;

    public static long ToTenths(decimal percent) => Exact(percent * 10m, percent);

    public static decimal FromTenths(long tenths) => tenths / 10m;

    private static long Exact(decimal scaled, decimal original) =>
        scaled == decimal.Truncate(scaled)
            ? (long)scaled
            : throw new ArgumentException($"{original} has too many decimal places.");
}
