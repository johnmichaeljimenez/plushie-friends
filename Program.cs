using YesodScript.Runtime.Raylib.Web;

public static class Program
{
    public static void Main() => BrowserHost.Start(PFVM.Create);
}
