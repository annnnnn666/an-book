using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;

[assembly: AssemblyTitle(Keybox.Program.DisplayName)]
[assembly: AssemblyProduct(Keybox.Program.DisplayName)]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]
[assembly: AssemblyInformationalVersion("1.0.0")]

namespace Keybox
{
    internal static class Program
    {
        internal const string DisplayName = "An-Book";

        [STAThread]
        private static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            var sid = System.Security.Principal.WindowsIdentity.GetCurrent().User.Value;
            bool first;
            using (var mutex = new Mutex(true, "Local\\Keybox-" + sid, out first))
            using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\Keybox-Wake-" + sid))
            {
                if (!first) { wake.Set(); return; }
                try
                {
                    var data = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Keybox");
                    using (var window = new VaultWindow(data, wake)) Application.Run(window);
                }
                catch (Exception)
                {
                    MessageBox.Show("无法打开资料库。请确认 Windows 用户与资料库所属用户一致。", DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
        }
    }

    internal sealed class VaultWindow : Form
    {
        private const string Home = "https://keybox.local/index.html";
        private const int HotkeyId = 1;
        private const int HotkeyMessage = 0x0312;
        private const uint NoRepeat = 0x4000;
        private const int UseImmersiveDarkMode = 20;
        private const int BorderColor = 34;
        private const int CaptionColor = 35;
        private const int CaptionTextColor = 36;
        private readonly WebView2 web = new WebView2 { Dock = DockStyle.Fill };
        private readonly NotifyIcon tray;
        private readonly Vault vault;
        private readonly string dataDirectory;
        private readonly Icon windowIcon;
        private readonly Action<Exception> reportStartupFailure;
        private readonly Action<WebView2> inspectView;
        private readonly System.Windows.Forms.Timer clipboardTimer = new System.Windows.Forms.Timer { Interval = 30000 };
        private readonly RegisteredWaitHandle wakeHandler;
        private uint clipboardSequence;
        private bool ownsClipboard;
        private bool exiting;
        private bool registered;
        private bool initialized;
        private bool fileDialogOpen;
        internal TrayMenu TrayPopup { get; private set; }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("user32.dll")]
        private static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll")]
        private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        internal VaultWindow(string dataDirectory, EventWaitHandle wake, Action<Exception> reportStartupFailure = null, Action<WebView2> inspectView = null)
        {
            this.dataDirectory = dataDirectory;
            this.reportStartupFailure = reportStartupFailure;
            this.inspectView = inspectView;
            vault = new Vault(Path.Combine(dataDirectory, "vault.bin"));
            Text = Program.DisplayName;
            windowIcon = Icon.ExtractAssociatedIcon(Application.ExecutablePath) ?? (Icon)SystemIcons.Application.Clone();
            Icon = windowIcon;
            Width = 1050;
            Height = 735;
            MinimumSize = new Size(610, 480);
            StartPosition = FormStartPosition.CenterScreen;
            Controls.Add(web);
            TrayPopup = new TrayMenu(() => WindowIsShown, ToggleWindow, () => { exiting = true; Close(); });
            tray = new NotifyIcon { Icon = Icon, Text = Program.DisplayName, ContextMenuStrip = TrayPopup, Visible = true };
            tray.DoubleClick += (sender, args) => ShowWindow();
            clipboardTimer.Tick += (sender, args) => ClearOwnClipboard();
            CreateHandle();
            wakeHandler = ThreadPool.RegisterWaitForSingleObject(wake, (state, timedOut) =>
            {
                if (!exiting && !IsDisposed) try { BeginInvoke((Action)ShowWindow); } catch (InvalidOperationException) { }
            }, null, Timeout.Infinite, false);
        }

        protected override void OnHandleCreated(EventArgs args)
        {
            base.OnHandleCreated(args);
            if (vault != null) ApplyWindowTheme(vault.State.theme);
        }

        private void ApplyWindowTheme(string theme)
        {
            var dark = theme == "gold";
            var background = Color.FromArgb(244, 246, 250);
            if (dark) background = Color.FromArgb(23, 23, 26);
            else if (theme == "glass") background = Color.FromArgb(238, 241, 247);
            BackColor = background;
            web.DefaultBackgroundColor = background;

            var darkMode = dark ? 1 : 0;
            if (DwmSetWindowAttribute(Handle, UseImmersiveDarkMode, ref darkMode, sizeof(int)) != 0)
                DwmSetWindowAttribute(Handle, 19, ref darkMode, sizeof(int));
            var border = dark ? ColorTranslator.ToWin32(Color.FromArgb(37, 38, 42)) : -1;
            var caption = dark ? ColorTranslator.ToWin32(background) : -1;
            var text = dark ? ColorTranslator.ToWin32(Color.FromArgb(236, 232, 220)) : -1;
            DwmSetWindowAttribute(Handle, BorderColor, ref border, sizeof(int));
            DwmSetWindowAttribute(Handle, CaptionColor, ref caption, sizeof(int));
            DwmSetWindowAttribute(Handle, CaptionTextColor, ref text, sizeof(int));
        }

        protected override async void OnShown(EventArgs args)
        {
            base.OnShown(args);
            if (initialized) return;
            initialized = true;
            try
            {
                var assetFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app");
                var webProfile = Path.Combine(dataDirectory, "WebView2");
                var environment = await CoreWebView2Environment.CreateAsync(null, webProfile);
                await web.EnsureCoreWebView2Async(environment);
                var view = web.CoreWebView2;
                view.SetVirtualHostNameToFolderMapping("keybox.local", assetFolder, CoreWebView2HostResourceAccessKind.Deny);
                view.Settings.AreDevToolsEnabled = false;
                view.Settings.AreDefaultContextMenusEnabled = false;
                view.Settings.AreBrowserAcceleratorKeysEnabled = false;
                view.Settings.IsPasswordAutosaveEnabled = false;
                view.Settings.IsGeneralAutofillEnabled = false;
                view.Settings.IsStatusBarEnabled = false;
                view.NavigationStarting += (sender, request) => request.Cancel = request.Uri != Home;
                view.NewWindowRequested += (sender, request) => request.Handled = true;
                view.PermissionRequested += (sender, request) => request.State = CoreWebView2PermissionState.Deny;
                view.DownloadStarting += (sender, request) => request.Cancel = true;
                view.WebMessageReceived += OnMessage;
                registered = Register(vault.State.shortcut);
                if (inspectView != null) inspectView(web);
                view.Navigate(Home);
            }
            catch (Exception error)
            {
                if (reportStartupFailure != null) reportStartupFailure(error);
                else MessageBox.Show(this, "无法启动界面。请确认已安装 Microsoft Edge WebView2 Runtime，并完整解压程序。", Program.DisplayName, MessageBoxButtons.OK, MessageBoxIcon.Error);
                exiting = true;
                Close();
            }
        }

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == HotkeyMessage && message.WParam.ToInt32() == HotkeyId) ToggleWindow();
            base.WndProc(ref message);
        }

        protected override void OnFormClosing(FormClosingEventArgs args)
        {
            if (!exiting && args.CloseReason == CloseReason.UserClosing)
            {
                args.Cancel = true;
                HideWindow();
            }
            base.OnFormClosing(args);
        }

        protected override void OnResize(EventArgs args)
        {
            base.OnResize(args);
            if (WindowState == FormWindowState.Minimized && web != null && web.CoreWebView2 != null)
                Send(new { notice = "hidden" });
        }

        protected override void OnFormClosed(FormClosedEventArgs args)
        {
            exiting = true;
            wakeHandler.Unregister(null);
            if (registered) UnregisterHotKey(Handle, HotkeyId);
            ClearOwnClipboard();
            clipboardTimer.Dispose();
            tray.Dispose();
            TrayPopup.Dispose();
            windowIcon.Dispose();
            base.OnFormClosed(args);
        }

        private bool WindowIsShown { get { return Visible && WindowState != FormWindowState.Minimized; } }

        private void ToggleWindow()
        {
            if (fileDialogOpen) return;
            if (WindowIsShown) HideWindow();
            else ShowWindow();
        }

        private void HideWindow()
        {
            if (web.CoreWebView2 != null) Send(new { notice = "hidden" });
            Hide();
        }

        private void ShowWindow()
        {
            Show();
            if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
            Activate();
            SetForegroundWindow(Handle);
            if (web.CoreWebView2 != null)
            {
                web.Focus();
                Send(new { notice = "shown" });
            }
        }

        private bool Register(string[] keys)
        {
            uint modifiers = NoRepeat;
            if (keys.Contains("Alt")) modifiers |= 1;
            if (keys.Contains("Ctrl")) modifiers |= 2;
            if (keys.Contains("Shift")) modifiers |= 4;
            return RegisterHotKey(Handle, HotkeyId, modifiers, keys.Last()[0]);
        }

        private void Save(VaultState next)
        {
            var themeChanged = vault.State.theme != next.theme;
            var previous = vault.State.shortcut;
            if (previous.SequenceEqual(next.shortcut))
            {
                vault.Save(next);
                if (themeChanged) ApplyWindowTheme(next.theme);
                return;
            }
            if (registered) UnregisterHotKey(Handle, HotkeyId);
            registered = Register(next.shortcut);
            if (!registered)
            {
                registered = Register(previous);
                throw new InvalidDataException("该组合键不可用或已被占用，请换一个。");
            }
            try { vault.Save(next); }
            catch
            {
                UnregisterHotKey(Handle, HotkeyId);
                registered = Register(previous);
                throw;
            }
            if (themeChanged) ApplyWindowTheme(next.theme);
        }

        private void Send(object message) { web.CoreWebView2.PostWebMessageAsJson(Vault.Json.Serialize(message)); }

        private void OnMessage(object sender, CoreWebView2WebMessageReceivedEventArgs request)
        {
            if (request.Source != Home) return;
            int id = 0;
            try
            {
                var json = request.WebMessageAsJson;
                if (json.Length > Vault.MaxBytes) return;
                var message = Vault.Json.Deserialize<Dictionary<string, object>>(json);
                id = Convert.ToInt32(message["id"]);
                object result;
                switch ((string)message["action"])
                {
                    case "load": result = new { state = vault.State, shortcutActive = registered }; break;
                    case "save": Save(Vault.Parse(Vault.Json.Serialize(message["state"]))); result = true; break;
                    case "copy": CopyText((string)message["value"], (bool)message["sensitive"]); result = true; break;
                    case "export": result = WithFileDialog(Export); break;
                    case "import": result = WithFileDialog(() => Import((string)message["code"])); break;
                    default: throw new InvalidDataException("无法识别操作。");
                }
                if (id > 0) Send(new { id, result });
            }
            catch (Exception failure)
            {
                if (id <= 0 || exiting) return;
                var text = failure is InvalidDataException ? failure.Message : "操作失败，请检查文件权限或稍后重试。";
                if (failure is ExternalException) text = "剪贴板暂时不可用，请重试。";
                Send(new { id, error = text });
            }
        }

        private object WithFileDialog(Func<object> action)
        {
            if (fileDialogOpen) throw new InvalidDataException("请先完成当前文件操作。");
            fileDialogOpen = true;
            try { return action(); }
            finally { fileDialogOpen = false; }
        }

        private object Export()
        {
            using (var picker = new SaveFileDialog { AddExtension = true, DefaultExt = "keybox", Filter = Program.DisplayName + "加密备份 (*.keybox)|*.keybox", FileName = Program.DisplayName + "-" + DateTime.Now.ToString("yyyyMMdd") + ".keybox", RestoreDirectory = true, OverwritePrompt = true })
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return null;
                if (!string.Equals(Path.GetExtension(picker.FileName), ".keybox", StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("请使用 .keybox 文件扩展名。");
                return new { name = Path.GetFileName(picker.FileName), code = vault.Export(picker.FileName) };
            }
        }

        private object Import(string code)
        {
            using (var picker = new OpenFileDialog { Filter = Program.DisplayName + "加密备份 (*.keybox)|*.keybox", RestoreDirectory = true, CheckFileExists = true, Multiselect = false })
            {
                if (picker.ShowDialog(this) != DialogResult.OK) return null;
                var imported = Vault.ReadBackup(picker.FileName, code);
                int added;
                var merged = Vault.Merge(vault.State, imported, out added);
                var addedCategories = merged.categories.Count - vault.State.categories.Count;
                Save(merged);
                return new { state = vault.State, added, addedCategories };
            }
        }

        private void CopyText(string value, bool sensitive)
        {
            if (string.IsNullOrEmpty(value) || value.Length > 4096) throw new InvalidDataException("没有可复制的内容。");
            var content = new DataObject();
            content.SetText(value, TextDataFormat.UnicodeText);
            if (sensitive)
            {
                content.SetData("ExcludeClipboardContentFromMonitorProcessing", new MemoryStream(BitConverter.GetBytes(1)));
                content.SetData("CanIncludeInClipboardHistory", new MemoryStream(BitConverter.GetBytes(0)));
                content.SetData("CanUploadToCloudClipboard", new MemoryStream(BitConverter.GetBytes(0)));
            }
            Clipboard.SetDataObject(content, true, 4, 35);
            clipboardTimer.Stop();
            ownsClipboard = sensitive;
            if (!sensitive) return;
            clipboardSequence = GetClipboardSequenceNumber();
            clipboardTimer.Start();
        }

        private void ClearOwnClipboard()
        {
            clipboardTimer.Stop();
            if (!ownsClipboard) return;
            ownsClipboard = false;
            if (GetClipboardSequenceNumber() != clipboardSequence) return;
            try { Clipboard.Clear(); } catch (ExternalException) { }
        }
    }
}
