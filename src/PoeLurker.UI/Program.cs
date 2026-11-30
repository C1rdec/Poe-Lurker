namespace PoeLurker.UI;

using Velopack;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        VelopackApp.Build().Run();
        new App().Run();
    }
}
