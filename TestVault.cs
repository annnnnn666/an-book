using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace Keybox
{
    internal static class TestVault
    {
        [STAThread]
        private static void Main(string[] args)
        {
            var directory = Path.GetFullPath(args[0]);
            Directory.CreateDirectory(directory);
            if (args.Length > 1 && args[1] == "ui")
            {
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                using (var wake = new EventWaitHandle(false, EventResetMode.AutoReset))
                using (var window = new VaultWindow(directory, wake, error => File.WriteAllText(Path.Combine(directory, "startup-error.txt"), error.ToString()), web =>
                {
                    web.NavigationCompleted += async (sender, completed) =>
                    {
                        try
                        {
                            if (!completed.IsSuccess) throw new InvalidOperationException(completed.WebErrorStatus.ToString());
                            for (var attempt = 0; attempt < 40; attempt++)
                            {
                                if (await web.ExecuteScriptAsync("document.querySelector('.vault-shell')?.getAttribute('aria-busy')==='false'") == "true") break;
                                await Task.Delay(100);
                            }
                            await Script(web, "document.querySelector('.vault-shell').getAttribute('aria-busy')==='false'");
                            Check(web.FindForm().Text == "An-Book", "desktop display name");
                            await Script(web, "document.title==='An-Book' && document.querySelector('.vault-brand').textContent.trim()==='An-Book'");
                            await Script(web, "document.querySelectorAll('.top button').length===3 && !document.querySelector('.top [data-do=hide]')");
                            Check(web.FindForm().MinimizeBox && web.FindForm().ControlBox, "native window controls are available");
                            var reopen = File.Exists(Path.Combine(directory, "vault.bin"));
                            if (!reopen)
                            {
                                await Script(web, "document.querySelector('#frost-keybox').dataset.theme==='formal' && !document.querySelector('.category-list button') && !document.querySelector('.vault-row') && document.querySelector('.vault-logo').naturalWidth>0");
                                await Capture(web, Path.Combine(directory, "empty.png"));
                                await CheckTheme(web, "gold", "rgb(23, 23, 26)");
                                await Capture(web, Path.Combine(directory, "gold.png"));
                                await CheckTheme(web, "glass", "rgb(238, 241, 247)");
                                await CheckTheme(web, "formal", "rgb(244, 246, 250)");
                                await CheckTrayMenu((VaultWindow)web.FindForm(), directory);
                                await Script(web, "document.querySelector('.vault-bar [data-do=add]').click();document.querySelector('#vault-category').value==='' ");
                                await Script(web, "document.querySelector('#vault-name').value='集成测试';document.querySelector('#vault-address').value='https://fixture.invalid';document.querySelector('#vault-account').value='fixture-user';document.querySelector('#vault-key').value='fixture-only';document.querySelector('#vault-labels').value='生产，迁移验证，测试，生产';document.querySelector('dialog form').requestSubmit();true");
                                await Task.Delay(240);
                                await Script(web, "document.querySelector('.vault-row .kind').textContent==='未分类'");
                                await CheckLabels(web);
                                await Script(web, "const filter=document.querySelector('#vault-tag-menu');document.querySelector('[popovertarget=vault-tag-menu]').click();filter.querySelector('[data-choice=生产]').click();filter.dataset.value==='生产' && document.querySelectorAll('.vault-row').length===1");
                                await Script(web, "document.querySelector('[data-do=add-category]').click();document.querySelector('#vault-new-category').value='自定义服务器';document.querySelector('dialog form').requestSubmit();true");
                                await Task.Delay(240);
                                await Script(web, "document.querySelector('.category-list').textContent.includes('自定义服务器')");
                                await Script(web, "document.querySelector('.vault-bar [data-do=add]').click();document.querySelector('#vault-category').value==='' ");
                                await Script(web, "document.querySelector('dialog [data-do=close]').click();document.querySelector('[data-filter=all]').click();const search=document.querySelector('.vault-search input');search.value='测试 迁移验证';search.dispatchEvent(new Event('input'));document.querySelectorAll('.vault-row').length===1");
                                await CheckRecordActions(web, directory);
                                await Script(web, "document.querySelector('[data-do=settings]').click();document.querySelector('[data-do=record]').click();document.dispatchEvent(new KeyboardEvent('keydown',{key:'j',ctrlKey:true,altKey:true,shiftKey:true,cancelable:true}));true");
                                await Task.Delay(220);
                                await Script(web, "document.querySelector('dialog kbd').textContent.includes('J')");
                                if (web.FindForm().Handle != IntPtr.Zero)
                                {
                                    SendMessage(web.FindForm().Handle, 0x0312, new IntPtr(1), IntPtr.Zero);
                                    Check(!web.FindForm().Visible, "hotkey message hides the window");
                                    SendMessage(web.FindForm().Handle, 0x0312, new IntPtr(1), IntPtr.Zero);
                                    Check(web.FindForm().Visible, "hotkey message shows the window");
                                }
                            }
                            else
                            {
                                await Script(web, "document.querySelector('.vault-row .kind').textContent==='未分类' && document.querySelector('.category-list').textContent.includes('自定义服务器')");
                                await CheckLabels(web);
                                await Script(web, "document.querySelector('#vault-list-secrets').ariaPressed==='false' && document.querySelector('.vault-meta [data-copy=secret]').textContent==='••••••••••'");
                                await Script(web, "document.querySelector('[data-do=settings]').click();document.querySelector('dialog kbd').textContent.includes('J')");
                            }
                            File.WriteAllText(Path.Combine(directory, reopen ? "reopen-ok.txt" : "ui-ok.txt"), "PASS");
                        }
                        catch (Exception error) { File.WriteAllText(Path.Combine(directory, "startup-error.txt"), error.ToString()); }
                        finally { Application.Exit(); }
                    };
                })) Application.Run(window);
                return;
            }
            var path = Path.Combine(directory, "core.bin");
            var backup = Path.Combine(directory, "core.keybox");
            var tampered = Path.Combine(directory, "wrong.keybox");
            var state = VaultState.Empty();
            var vault = new Vault(path);
            Check(vault.State.categories.Count == 0 && vault.State.records.Count == 0 && vault.State.theme == "formal", "empty vault and formal theme");
            var category = new Category { id = new string('a', 32), name = "服务器" };
            state.categories.Add(category);
            var sample = "fixture-secret-隔离测试";
            state.records.Add(new Record { id = 1, category = "", name = "测试一", address = "host.invalid", account = "fixture", secret = sample, environment = "test", labels = "外部", note = "测试" });
            state.records.Add(new Record { id = 2, category = category.id, name = "测试二", address = "host.invalid", account = "fixture", secret = sample, environment = "prod", labels = "办公", note = "验证" });
            vault.Save(state);
            var reloaded = new Vault(path);
            Check(reloaded.State.records[0].secret == sample && reloaded.State.records[0].category == "", "DPAPI round trip and uncategorized record");
            Check(reloaded.State.records[0].labels == "外部，测试" && reloaded.State.records[0].environment == "", "legacy environment becomes a tag on load");
            Check(Vault.Parse(Vault.Json.Serialize(reloaded.State)).records[0].labels == "外部，测试", "legacy tag migration is idempotent");
            Check(!Encoding.UTF8.GetString(File.ReadAllBytes(path)).Contains(sample), "no plaintext in local store");
            var code = vault.Export(backup);
            Check(code.Length == 43 && !Encoding.UTF8.GetString(File.ReadAllBytes(backup)).Contains(sample), "encrypted portable backup");
            var imported = Vault.ReadBackup(backup, code);
            Check(imported.records[1].secret == sample && imported.categories[0].name == "服务器", "authenticated backup round trip");
            Check(imported.records[1].labels == "办公，生产", "legacy backup migration keeps existing labels");
            ExpectInvalid(() => Vault.ReadBackup(backup, (code[0] == 'A' ? "B" : "A") + code.Substring(1)), "incorrect recovery code");
            var bytes = File.ReadAllBytes(backup);
            bytes[bytes.Length - 1] ^= 1;
            File.WriteAllBytes(tampered, bytes);
            ExpectInvalid(() => Vault.ReadBackup(tampered, code), "corrupt backup");
            int inserted;
            var merged = Vault.Merge(VaultState.Empty(), imported, out inserted);
            Check(inserted == 2 && merged.records[1].category == merged.categories[0].id, "merge remaps categories");
            merged = Vault.Merge(merged, imported, out inserted);
            Check(inserted == 0 && merged.records.Count == 2 && merged.categories.Count == 1, "repeat import is idempotent");
            merged.categories.Add(new Category { id = new string('b', 32), name = "服务器 " });
            ExpectInvalid(() => vault.Save(merged), "duplicate category rejected");
            Check(new Vault(path).State.records.Count == 2, "failed save preserves previous store");
        }

        private static void Check(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException(description);
            Console.WriteLine("PASS " + description);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr handle, int message, IntPtr first, IntPtr second);

        [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);

        private static Task CheckLabels(Microsoft.Web.WebView2.WinForms.WebView2 web)
        {
            return Script(web, "const row=document.querySelector('.vault-row');const labels=[...row.querySelectorAll('.vault-badges .tag.custom')];const name=row.querySelector('.record-name');const middle=node=>{const bounds=node.getBoundingClientRect();return bounds.top+bounds.height/2};labels.map(label=>label.textContent).join('|')==='生产|迁移验证|测试' && getComputedStyle(labels[0]).getPropertyValue('--tone').trim()==='#e5484d' && labels.every(badge=>Math.abs(middle(badge)-middle(name))<1)");
        }

        private static async Task CheckRecordActions(Microsoft.Web.WebView2.WinForms.WebView2 web, string directory)
        {
            await Script(web, "const actions=[...document.querySelectorAll('.record-actions button')];actions.map(button=>button.ariaLabel).join('|')==='复制全部|查看详情|编辑记录|删除记录' && actions.every(button=>button.textContent==='' && button.title && button.querySelector('svg'))");
            await Script(web, "const icons=[...document.querySelectorAll('.record-actions svg')];['copy','file-text','pencil','trash-2'].every((name,index)=>icons[index].classList.contains('lucide-'+name))");
            await Script(web, "const fields=[...document.querySelectorAll('.vault-meta button')];fields.map(button=>button.dataset.copy).join('|')==='address|account|secret' && fields[2].textContent==='••••••••••'");
            await Script(web, "const separators=[...document.querySelectorAll('.vault-meta .field-separator')];separators.length===2 && separators.every(separator=>separator.textContent==='|' && separator.getAttribute('aria-hidden')==='true')");
            await Capture(web, Path.Combine(directory, "record.png"));
            var pointer = await web.ExecuteScriptAsync("(()=>{const bounds=document.querySelector('.vault-meta [data-copy=account]').getBoundingClientRect();return {type:'mouseMoved',x:bounds.left+bounds.width/2,y:bounds.top+bounds.height/2}})()");
            await web.CoreWebView2.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", pointer);
            await Task.Delay(240);
            await Script(web, "const field=document.querySelector('.vault-meta [data-copy=account]');field.matches(':hover') && getComputedStyle(field).backgroundColor!=='rgba(0, 0, 0, 0)' && getComputedStyle(field.closest('.vault-row')).backgroundColor==='rgba(0, 0, 0, 0)'");
            await Capture(web, Path.Combine(directory, "record-hover.png"));
            var window = web.FindForm();
            var originalWidth = window.Width;
            window.Width = window.MinimumSize.Width;
            await Task.Delay(180);
            await Script(web, "const row=document.querySelector('.vault-row').getBoundingClientRect();[...document.querySelectorAll('.record-actions button')].every(button=>button.getBoundingClientRect().right<=row.right && button.getBoundingClientRect().width>=24)");
            await CheckLabels(web);
            await Capture(web, Path.Combine(directory, "record-narrow.png"));
            window.Width = originalWidth;
            await CheckListSecrets(web, directory);

            var expectedValues = new[] { "https://fixture.invalid", "fixture-user", "fixture-only" };
            var keys = new[] { "address", "account", "secret" };
            for (var index = 0; index < keys.Length; index++)
            {
                await Script(web, "document.querySelector('.vault-meta [data-copy=" + keys[index] + "]').click();true");
                await Task.Delay(150);
                Check(Clipboard.GetText() == expectedValues[index], "direct field copy " + keys[index]);
            }
            await Script(web, "document.querySelector('.record-actions [data-copy=all]').click();true");
            await Task.Delay(200);
            Check(Clipboard.GetText() == "地址：https://fixture.invalid\r\n账号：fixture-user\r\n密码：fixture-only", "copy all writes three lines in order");
            Check(Clipboard.GetDataObject().GetDataPresent("CanIncludeInClipboardHistory"), "copy all uses sensitive clipboard protection");
            await Script(web, "document.querySelector('.record-actions [data-do=detail]').click();document.querySelectorAll('dialog .field-copy').length===3 && document.querySelector('dialog [data-copy=secret]').textContent==='••••••••••'");
            await Script(web, "document.querySelector('dialog [data-copy=secret]').click();true");
            await Task.Delay(150);
            Check(Clipboard.GetText() == expectedValues[2], "masked password can be copied in details");
            await Capture(web, Path.Combine(directory, "details.png"));
            await Script(web, "document.querySelector('dialog [data-do=close]').click();document.querySelector('.record-actions [data-do=edit]').click();document.querySelector('#vault-name').value==='集成测试' && !document.querySelector('dialog [name=environment]')");
            await Script(web, "document.querySelector('dialog [data-do=close]').click();document.querySelector('.record-actions [data-do=delete]').click();document.querySelector('dialog [data-do=confirm-delete]')!==null");
            await Script(web, "document.querySelector('dialog [data-do=close]').click();document.querySelectorAll('.vault-row').length===1");
        }

        private static async Task CheckListSecrets(Microsoft.Web.WebView2.WinForms.WebView2 web, string directory)
        {
            await Script(web, "const sort=document.querySelector('#vault-order-menu');const trigger=document.querySelector('[popovertarget=vault-order-menu]');trigger.click();sort.matches(':popover-open') && trigger.textContent.trim()==='' && sort.querySelector('[data-choice=default]').getBoundingClientRect().height>=40 && sort.getBoundingClientRect().width>=190");
            await Capture(web, Path.Combine(directory, "sort-menu.png"));
            await Script(web, "const sort=document.querySelector('#vault-order-menu');sort.querySelector('[data-choice=name]').click();sort.dataset.value==='name' && !sort.matches(':popover-open') && document.querySelector('[popovertarget=vault-order-menu]').title.includes('名称排序')");
            await Script(web, "const toggle=document.querySelector('#vault-list-secrets');toggle.ariaPressed==='false' && !toggle.textContent.trim() && toggle.title==='显示列表全部密码' && getComputedStyle(toggle.querySelector('.eye-slash')).display==='none'");
            await Script(web, "const toggle=document.querySelector('#vault-list-secrets');toggle.click();toggle.ariaPressed==='true' && toggle.title==='隐藏列表全部密码' && getComputedStyle(toggle.querySelector('.eye-slash')).display!=='none' && document.querySelector('.vault-meta [data-copy=secret]').textContent==='fixture-only'");
            await Capture(web, Path.Combine(directory, "record-revealed.png"));
            await Script(web, "const toggle=document.querySelector('#vault-list-secrets');toggle.click();toggle.ariaPressed==='false' && document.querySelector('.vault-meta [data-copy=secret]').textContent==='••••••••••'");
            await Script(web, "document.querySelector('#vault-list-secrets').click();true");
            var window = web.FindForm();
            SendMessage(window.Handle, 0x0312, new IntPtr(1), IntPtr.Zero);
            await Task.Delay(180);
            SendMessage(window.Handle, 0x0312, new IntPtr(1), IntPtr.Zero);
            await Task.Delay(180);
            await Script(web, "document.querySelector('#vault-list-secrets').ariaPressed==='false' && document.querySelector('.vault-meta [data-copy=secret]').textContent==='••••••••••'");
        }

        private static async Task CheckTrayMenu(VaultWindow window, string directory)
        {
            var menu = window.TrayPopup;
            Check(menu.Items.Count == 2, "tray shows two actions");
            var anchor = window.PointToScreen(new System.Drawing.Point(24, 24));
            menu.Show(anchor);
            Check(menu.Visible && menu.Items[0].Text == "隐藏窗口", "tray shows hide when visible");
            menu.Close();
            menu.Items[0].PerformClick();
            Check(!window.Visible, "tray action hides window");
            menu.Show(anchor);
            Check(menu.Visible && menu.Items[0].Text == "打开 An-Book", "tray shows open when hidden");
            Check(menu.Items[1].Text == "退出 An-Book", "tray keeps exit action");
            menu.Items[0].Select();
            await Task.Delay(160);
            using (var image = new System.Drawing.Bitmap(menu.Width, menu.Height))
            {
                menu.DrawToBitmap(image, menu.ClientRectangle);
                image.Save(Path.Combine(directory, "tray.png"));
            }
            menu.Close();
            menu.Items[0].PerformClick();
            Check(window.Visible, "tray action reopens window");
        }

        private static async Task CheckTheme(Microsoft.Web.WebView2.WinForms.WebView2 web, string theme, string cssBackground)
        {
            await Script(web, "document.querySelector('[data-skin=" + theme + "]').click();true");
            await Task.Delay(500);
            await Script(web, "document.querySelector('#frost-keybox').dataset.theme==='" + theme + "' && getComputedStyle(document.documentElement).backgroundColor==='" + cssBackground + "'");
            var dark = theme == "gold";
            if (dark) Check(web.DefaultBackgroundColor.ToArgb() == System.Drawing.Color.FromArgb(23, 23, 26).ToArgb(), "WebView background follows black-gold theme");
            var frameColors = dark ? new[] { 0x002A2625, 0x001A1717, 0x00DCe8ec } : new[] { -1, -1, -1 };
            for (var index = 0; index < frameColors.Length; index++)
            {
                int color;
                if (DwmGetWindowAttribute(web.FindForm().Handle, 34 + index, out color, sizeof(int)) == 0)
                    Check(color == frameColors[index], theme + " native frame color " + (34 + index));
            }
        }

        private static async Task Script(Microsoft.Web.WebView2.WinForms.WebView2 web, string js)
        {
            var result = await web.ExecuteScriptAsync("(() => { " + js.Substring(0, js.LastIndexOf(';') + 1) + " return Boolean(" + js.Substring(js.LastIndexOf(';') + 1) + "); })()");
            if (result != "true") throw new InvalidOperationException(js + " returned " + result);
        }

        private static async Task Capture(Microsoft.Web.WebView2.WinForms.WebView2 web, string file)
        {
            using (var stream = File.Create(file)) await web.CoreWebView2.CapturePreviewAsync(Microsoft.Web.WebView2.Core.CoreWebView2CapturePreviewImageFormat.Png, stream);
        }

        private static void ExpectInvalid(Action action, string description)
        {
            try { action(); }
            catch (InvalidDataException) { Check(true, description); return; }
            Check(false, description);
        }
    }
}
