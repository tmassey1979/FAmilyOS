namespace FamilyOS.Maui.Controls;

/// <summary>
/// Pull-to-refresh that always stops its spinner. A plain RefreshView stays in the
/// refreshing state until code sets IsRefreshing back to false, which no page did, so
/// the spinner spun forever after every pull (#33).
/// </summary>
public sealed class FoRefreshView : RefreshView
{
    public FoRefreshView(Func<Task> refresh)
    {
        ArgumentNullException.ThrowIfNull(refresh);
        Command = new Command(async () =>
        {
            try
            {
                await refresh();
            }
            finally
            {
                IsRefreshing = false;
            }
        });
    }
}
