using System;
using System.ComponentModel;
using System.Drawing;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace PetLink
{
    internal sealed partial class MainForm
    {
        readonly ContextMenuStrip menu = new ContextMenuStrip {
            ShowImageMargin = false, ShowCheckMargin = false, Font = Style.Body,
            RenderMode = ToolStripRenderMode.System, BackColor = Color.White
        };
        Task<WifiNetwork[]> scan;
        Control menuAnchor;

        void BeginMenu(Control anchor, string title, int width)
        {
            menu.Close();
            while (menu.Items.Count > 0) menu.Items[0].Dispose();
            menuAnchor = anchor;
            menu.MinimumSize = new Size(Math.Max(D(width), anchor.Width), 0);
            menu.MaximumSize = new Size(D(475), Math.Min(D(422), Screen.FromControl(anchor).WorkingArea.Height - D(16)));
            MenuItem(title, null);
        }

        ToolStripMenuItem MenuItem(string name, Action select)
        {
            var item = new ToolStripMenuItem(name.Replace("&", "&&")) {
                Enabled = select != null, Padding = new Padding(D(10), D(6), D(10), D(6))
            };
            if (select != null) item.Click += delegate { select(); };
            menu.Items.Add(item);
            return item;
        }

        void OpenMenu(bool above)
        {
            int y = above ? -D(3) : menuAnchor.Height + D(3);
            menu.Show(menuAnchor, new Point(0, y), above ?
                ToolStripDropDownDirection.AboveRight : ToolStripDropDownDirection.BelowRight);
        }

        void ShowPorts(object sender, EventArgs e)
        {
            RefreshPorts();
            BeginMenu(ports, T("选择 HUSB 串口", "Select the HUSB port"), 205);
            foreach (string port in portNames) {
                MenuItem(port, delegate {
                    selectedPort = port;
                    feedback = null;
                    UpdateStatus();
                });
            }
            if (portNames.Length == 0) MenuItem(T("没有可用串口", "No ports available"), null);
            OpenMenu(false);
        }

        void ShowHistory(object sender, EventArgs e)
        {
            BeginMenu(ip, T("最近连接的屏幕", "Recent displays"), 240);
            string[] history = prefs.History;
            foreach (string value in history) {
                MenuItem(value, delegate {
                    ip.Box.Text = value;
                    ip.Box.Focus();
                    ip.Box.SelectAll();
                });
            }
            if (history.Length == 0) MenuItem(T("成功连接后会在这里显示 IP", "Connect to save an IP here"), null);
            else {
                menu.Items.Add(new ToolStripSeparator());
                MenuItem(T("清空历史记录", "Clear history"), delegate {
                    if (Array.IndexOf(history, ip.Box.Text.Trim()) >= 0) ip.Box.Clear();
                    savedPrefs = prefs.ClearHistory();
                    UpdateStatus();
                    ip.Box.Focus();
                }).ForeColor = Style.Warning;
            }
            OpenMenu(false);
        }

        async void ShowNetworks(object sender, EventArgs e)
        {
            if (IsDisposed || Disposing || wireless || !ssid.Enabled) return;
            BeginMenu(ssid, T("正在搜索附近的 2.4 GHz 网络…", "Scanning for 2.4 GHz networks…"), 338);
            OpenMenu(true);
            if (scan != null) return;
            scan = Task.Run(() => NearbyWifi.Scan());
            WifiNetwork[] networks = null;
            int error = 0;
            try { networks = await scan; }
            catch (Win32Exception ex) { error = ex.NativeErrorCode; }
            catch (Exception) { error = -1; }
            finally { scan = null; }
            // Never reopen a dismissed menu, or replace a different menu.
            if (IsDisposed || Disposing || wireless || !ssid.Enabled || !menu.Visible || menuAnchor != ssid) return;
            BeginMenu(ssid, T("本机附近的网络  ·  2.4 GHz", "Networks near this PC  ·  2.4 GHz"), 338);
            if (error == 5)
                MenuItem(T("请允许 Windows 位置访问，或手动输入", "Allow location access in Windows or type a name"), null);
            else if (error == 1167)
                MenuItem(T("未检测到无线网卡，请手动输入", "No Wi-Fi adapter. Type a network name."), null);
            else if (error != 0)
                MenuItem(T("扫描失败，请开启电脑 Wi-Fi 或手动输入", "Turn on Wi-Fi or type a network name."), null);
            else if (networks.Length == 0)
                MenuItem(T("未找到网络，可手动输入名称", "No networks found. Type a network name."), null);
            else {
                foreach (var network in networks) {
                    var item = MenuItem(network.Name, delegate {
                        ssid.Box.Text = network.Name;
                        // TextChanged clears the previous selection synchronously.
                        selectedSecureNetwork = network.Secure;
                        validation = null;
                        password.Box.Focus();
                    });
                    item.ShortcutKeyDisplayString = (network.Secure ? T("加密", "Secure") : T("开放", "Open")) +
                                                    "    " + network.Signal + "%";
                }
            }
            menu.Items.Add(new ToolStripSeparator());
            MenuItem(T("重新扫描", "Scan again"), delegate {
                BeginInvoke(new Action(delegate { ShowNetworks(this, EventArgs.Empty); }));
            }).ForeColor = Style.Blue;
            OpenMenu(true);
        }
    }
}
