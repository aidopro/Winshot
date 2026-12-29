// Offline-build launcher only. The SDK build produces the normal .NET apphost.
using System;
using System.Diagnostics;
using System.IO;
using System.Windows.Forms;
using System.Reflection;
[assembly:AssemblyProduct("Winshot")]
[assembly:AssemblyTitle("Winshot")]
[assembly:AssemblyFileVersion("1.8.0.0")]
class Launcher {
  [STAThread] static int Main(string[] args) {
    var root = AppDomain.CurrentDomain.BaseDirectory;
    var dotnet = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),"dotnet","dotnet.exe");
    try {
      if (!File.Exists(dotnet) || !Directory.Exists(Path.Combine(Path.GetDirectoryName(dotnet),"shared","Microsoft.WindowsDesktop.App")) ||
          Directory.GetDirectories(Path.Combine(Path.GetDirectoryName(dotnet),"shared","Microsoft.WindowsDesktop.App"),"8.*").Length==0)
          throw new Exception("Microsoft .NET 8 Desktop Runtime x64가 필요합니다.");
      if (!File.Exists(Path.Combine(root,"Winshot.dll"))) throw new Exception("압축을 모두 푼 폴더에서 실행해 주세요.");
      string command="\""+Path.Combine(root,"Winshot.dll")+"\"";
      foreach(var a in args) if (!a.Contains("\"") && !a.EndsWith("\\")) command+=" \""+a+"\"";
      using(var p=Process.Start(new ProcessStartInfo(dotnet,command){UseShellExecute=false, CreateNoWindow=true, WorkingDirectory=root})) {
        if(args.Length>0 && args[0]=="--self-test") { p.WaitForExit(); return p.ExitCode; }
        return 0;
      }
    } catch(Exception ex) {MessageBox.Show(ex.Message,"Winshot");return 1;}
  }
}
