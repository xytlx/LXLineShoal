using System;
using System.IO;
using System.Reflection;
using System.Windows;
using System.Windows.Media.Imaging;

[assembly: AssemblyTitle("LXLineShoal")]
[assembly: AssemblyProduct("LXLineShoal")]
[assembly: AssemblyVersion("0.1.1.0")]
[assembly: AssemblyFileVersion("0.1.1.0")]
[assembly: AssemblyCopyright("Copyright (c) 2026 xytlx")]

namespace Shoal
{
    static class Program
    {
        [STAThread]
        public static void Main()
        {
            var app = new Application();
            var data = Environment.GetEnvironmentVariable("LOCALAPPDATA");
            var view = new Workspace(String.IsNullOrEmpty(data) ? null :
                Path.Combine(data, "LXLineShoal", "language.txt"));
            var area = SystemParameters.WorkArea;
            var window = new Window {
                Title = "LXLineShoal", Content = view.Root, Icon = Workspace.Icon(),
                WindowStartupLocation = WindowStartupLocation.CenterScreen,
                Width = Math.Min(1256, area.Width), Height = Math.Min(810, area.Height),
                MinWidth = 940, MinHeight = 560
            };
            window.Closed += delegate { view.Cancel(); };
            app.Run(window);
        }
    }
}
