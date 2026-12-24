using System;
using System.Windows;
using AcadApp = Autodesk.AutoCAD.ApplicationServices.Application;

namespace CadAI.Host.AutoCAD
{
    /// <summary>
    /// 可选自动更新检查。当环境变量 CADAI_UPDATE_SHARE 未配置时直接跳过，不进行网络或共享目录探测。
    /// </summary>
    public static class Updater
    {
        public static string SharePath => Defaults.SharePath;

        private static readonly CadAI.Core.UpdateCheckOptions Options = new CadAI.Core.UpdateCheckOptions
        {
            ProductCaption = VersionInfo.Product,
            SharePath = Defaults.SharePath,
            VersionFileName = "CADAI.version.txt",
            SetupExePatterns = new[] { "CADAI-*-setup.exe" },
            RemoteDllName = "CadAI.Host.AutoCAD.dll",
            LocalVersion = () => typeof(Updater).Assembly.GetName().Version,
            ProgressLog = message => StartupLog.Write(message),
            ShowPrompt = (caption, message, directory, reachable) => CadAI.Core.UpdatePrompt.Show(caption, message, directory, reachable),
        };

        /// <summary>启动后台检查：GitHub Release 更新 + 每周赞助提示（同一窗口）；原共享目录更新保留为可选。</summary>
        public static void CheckAsync()
        {
            try
            {
                StartupNotice.Config = new NoticeConfig
                {
                    AppName = "CADAI",
                    ProductSlug = "CADAI",
                    Repo = "zly258/CADAI",
                    Subtitle = "AutoCAD 智能对话助手与 MCP 工具套件",
                    Description = "面向 Autodesk AutoCAD（2019–2026）的开源 CAD 智能对话、弹窗看门狗与 MCP 工具套件。",
                    CurrentVersion = VersionInfo.Version,
                    GiteeUrl = "https://gitee.com/zhangly1403/CADAI",
                    LicenseName = "GPL-3.0 License",
                };
                StartupNotice.InvokeOnUi = delegate(Action action)
                {
                    EventHandler handler = null;
                    handler = delegate(object sender, EventArgs e)
                    {
                        try { AcadApp.Idle -= handler; } catch { }
                        try { action(); } catch { }
                    };
                    AcadApp.Idle += handler;
                };
                StartupNotice.ScheduleStartupCheck(delegate(Window win)
                {
                    try { WindowService.OwnToAcad(win, modal: false); } catch { }
                    win.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                    win.Show();
                });
            }
            catch { }

            if (string.IsNullOrWhiteSpace(Options.SharePath)) return;
            CadAI.Core.UpdateChecker.BeginCheckAsync(Options);
        }

        /// <summary>执行一次同步检查。</summary>
        public static string CheckForUpdate(out string updateDirectory)
        {
            if (string.IsNullOrWhiteSpace(Options.SharePath))
            {
                updateDirectory = null;
                return null;
            }
            return CadAI.Core.UpdateChecker.CheckForUpdate(Options, out updateDirectory);
        }
    }
}
