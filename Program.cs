using YesodScript.Runtime;

#if BROWSER
using YesodScript.Runtime.Raylib.Web;
#endif

public static class Program
{
#if BROWSER
    public static void Main() => BrowserHost.Start(PFVM.Create);
#else
    [STAThread]
    public static void Main(string[] args) => new Bootstrap().RunWithVMFactory(args, PFVM.Create);
#endif
}
