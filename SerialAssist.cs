// COMPad 串口调试器  ——  界面与操作习惯沿用 SSCOM 5.13.1，原生支持 UTF-8
// 差别：接收/发送编码可选（UTF-8 / GBK / GB18030 / Big5 / ASCII / Latin-1），切换后历史数据按新编码重绘
using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.IO.Ports;
using System.Management;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace SerialAssist
{
    public class Packet
    {
        public DateTime T;
        public byte[] D;
        public Packet(DateTime t, byte[] d) { T = t; D = d; }
    }

    public class MainForm : Form
    {
        TextBox txtRx, txtTx, txtInterval, txtFile;
        ComboBox cbPort, cbBaud, cbParity, cbData, cbStop, cbEnc;
        Button btnOpen, btnTimer, btnSend;
        CheckBox chkHexShow, chkTs, chkWrap, chkHexSend, chkCrlf, chkDtr, chkRts, chkToFile, chkTop;
        Label lblStatus, lblCnt, lblTimeout;
        Panel pBar, pBottom;
        SplitContainer split;

        SerialPort sp;
        List<Packet> packets = new List<Packet>();
        long rxTotal = 0, txTotal = 0;
        System.Windows.Forms.Timer sendTimer;
        StreamWriter rxWriter;
        string filePath = null;
        volatile bool sendStop = false;
        string iniPath;
        MultiForm multiForm;
        bool wantOpen = false, autoReconnect = true, inWatch = false;
        string wantPort = "", wantDesc = "";
        System.Windows.Forms.Timer tWatch;
        ToolStripMenuItem miAutoRe, miTsLine;
        bool tsPerLine = true;
        List<byte> lineBuf = new List<byte>();
        System.Windows.Forms.Timer tFlush;
        Label lHint;
        int tickCount = 0;
        static readonly string[] EncNames = { "UTF-8", "GBK", "GB18030", "GB2312", "Big5", "UTF-16LE", "ASCII", "Latin-1" };
        static readonly string[] BaudList = { "9600", "19200", "38400", "57600", "115200", "230400", "460800", "921600", "1000000", "1500", "2000000", "2400", "4800", "3000000" };

        public MainForm()
        {
            Text = "串口调试助手  UTF-8版";
            ClientSize = new Size(980, 680);
            MinimumSize = new Size(900, 560);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9F);
            iniPath = Path.Combine(AppDir(), "serial_assist.ini");
            BuildUI();
            LoadIni();
            RefreshPorts();
            tWatch = new System.Windows.Forms.Timer();
            tWatch.Interval = 800;
            tWatch.Tick += WatchTick;
            tWatch.Start();
            tFlush = new System.Windows.Forms.Timer();
            tFlush.Interval = 120;
            tFlush.Tick += delegate { tFlush.Stop(); FlushPending(); };
            FormClosing += OnClosing;
        }

        static string AppDir()
        {
            return Path.GetDirectoryName(Application.ExecutablePath);
        }

        Button MkBtn(string text, int w, EventHandler h)
        {
            Button b = new Button();
            b.Text = text;
            b.Width = w;
            b.Height = 26;
            b.FlatStyle = FlatStyle.System;
            b.Margin = new Padding(0, 0, 4, 0);
            if (h != null) b.Click += h;
            return b;
        }

        Label MkLab(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = true;
            l.Margin = new Padding(6, 6, 2, 0);
            return l;
        }

        FlowLayoutPanel MkFlow()
        {
            FlowLayoutPanel f = new FlowLayoutPanel();
            f.AutoSize = true;
            f.AutoSizeMode = AutoSizeMode.GrowAndShrink;
            f.WrapContents = false;
            f.Margin = new Padding(0);
            return f;
        }

        int readTimeout = 50;
        int writeTimeout = 1000;

        Button Btn(string text, EventHandler h)
        {
            Button b = new Button();
            b.Text = text;
            b.FlatStyle = FlatStyle.System;
            b.Font = new Font("宋体", 9F);
            if (h != null) b.Click += h;
            return b;
        }

        Label Lab(string text)
        {
            Label l = new Label();
            l.Text = text;
            l.AutoSize = false;
            l.Font = new Font("宋体", 9F);
            l.TextAlign = ContentAlignment.MiddleLeft;
            return l;
        }

        CheckBox Chk(string text, EventHandler h)
        {
            CheckBox c = new CheckBox();
            c.Text = text;
            c.AutoSize = false;
            c.Font = new Font("宋体", 9F);
            if (h != null) c.CheckedChanged += h;
            return c;
        }

        ToolStripMenuItem MkItem(string text, EventHandler h)
        {
            ToolStripMenuItem it = new ToolStripMenuItem(text);
            if (h != null) it.Click += h;
            return it;
        }

        void BuildUI()
        {
            SuspendLayout();
            Font = new Font("宋体", 9F);
            ClientSize = new Size(792, 561);
            MinimumSize = new Size(800, 600);
            Text = "COMPad 串口调试器  v1.6  ·  原生 UTF-8";
            BackColor = SystemColors.Control;

            int W = ClientSize.Width;
            int H = ClientSize.Height;
            int r1 = 0, r2 = 26, r3 = 52, r4 = 78;
            int rTx = 106;

            // ---------------- 菜单 ----------------
            MenuStrip mnu = new MenuStrip();
            mnu.Font = new Font("宋体", 9F);
            mnu.Dock = DockStyle.Top;
            mnu.BackColor = SystemColors.Control;
            mnu.Padding = new Padding(2, 2, 0, 2);

            ToolStripMenuItem mPort = new ToolStripMenuItem("通讯端口");
            mPort.DropDownItems.Add(MkItem("打开串口", delegate { TogglePort(); }));
            mPort.DropDownItems.Add(MkItem("关闭串口", delegate { if (sp != null && sp.IsOpen) ClosePort(); }));
            mPort.DropDownItems.Add(MkItem("刷新端口列表", delegate { RefreshPorts(); }));
            mPort.DropDownItems.Add(new ToolStripSeparator());
            mPort.DropDownItems.Add(MkItem("退出", delegate { Close(); }));

            ToolStripMenuItem mSet = new ToolStripMenuItem("串口设置");
            ToolStripMenuItem mBaud = new ToolStripMenuItem("常用波特率");
            string[] quick = new string[] { "9600", "19200", "38400", "57600", "115200", "230400", "460800", "921600" };
            for (int i = 0; i < quick.Length; i++)
            {
                string v = quick[i];
                mBaud.DropDownItems.Add(MkItem(v, delegate { cbBaud.Text = v; }));
            }
            mSet.DropDownItems.Add(mBaud);
            mSet.DropDownItems.Add(MkItem("更多串口设置...", delegate { ShowMore(); }));
            mSet.DropDownItems.Add(new ToolStripSeparator());
            miAutoRe = MkItem("插拔后自动重连", delegate
            {
                autoReconnect = !autoReconnect;
                miAutoRe.Checked = autoReconnect;
                UpdateAutoReHint();
            });
            miAutoRe.Checked = autoReconnect;
            mSet.DropDownItems.Add(miAutoRe);

            ToolStripMenuItem miHexShow = MkItem("HEX显示", delegate { chkHexShow.Checked = !chkHexShow.Checked; });
            ToolStripMenuItem miTs = MkItem("加时间戳和分包显示", delegate { chkTs.Checked = !chkTs.Checked; });
            ToolStripMenuItem miWrap = MkItem("自动换行", delegate { chkWrap.Checked = !chkWrap.Checked; });
            miTsLine = MkItem("时间戳逐行显示（每行都带时间）", delegate
            {
                tsPerLine = !tsPerLine;
                miTsLine.Checked = tsPerLine;
                Rerender();
            });
            miTsLine.Checked = tsPerLine;
            ToolStripMenuItem mView = new ToolStripMenuItem("显示");
            mView.DropDownItems.Add(miHexShow);
            mView.DropDownItems.Add(miTs);
            mView.DropDownItems.Add(miTsLine);
            mView.DropDownItems.Add(miWrap);
            mView.DropDownItems.Add(new ToolStripSeparator());
            mView.DropDownItems.Add(MkItem("清除窗口", delegate { ClearRx(); }));
            mView.DropDownItems.Add(MkItem("保存数据...", delegate { SaveRx(); }));
            mView.DropDownItems.Add(MkItem("字体...", delegate { PickFont(); }));
            mView.DropDownOpening += delegate
            {
                miHexShow.Checked = chkHexShow.Checked;
                miTs.Checked = chkTs.Checked;
                miTsLine.Checked = tsPerLine;
                miWrap.Checked = chkWrap.Checked;
            };

            ToolStripMenuItem miHexSend = MkItem("HEX发送", delegate { chkHexSend.Checked = !chkHexSend.Checked; });
            ToolStripMenuItem miCrlf = MkItem("加回车换行", delegate { chkCrlf.Checked = !chkCrlf.Checked; });
            ToolStripMenuItem mSend = new ToolStripMenuItem("发送");
            mSend.DropDownItems.Add(MkItem("发送(Ctrl+Enter)", delegate { DoSend(); }));
            mSend.DropDownItems.Add(miHexSend);
            mSend.DropDownItems.Add(miCrlf);
            mSend.DropDownItems.Add(new ToolStripSeparator());
            mSend.DropDownItems.Add(MkItem("清发送区", delegate { txtTx.Clear(); }));
            mSend.DropDownOpening += delegate
            {
                miHexSend.Checked = chkHexSend.Checked;
                miCrlf.Checked = chkCrlf.Checked;
            };

            ToolStripMenuItem mTool = new ToolStripMenuItem("小工具");
            mTool.DropDownItems.Add(MkItem("多字符串...", delegate { OpenMulti(); }));
            mTool.DropDownItems.Add(MkItem("文本转C数组...", delegate { ShowArray(); }));
            mTool.DropDownItems.Add(new ToolStripSeparator());
            mTool.DropDownItems.Add(MkItem("更多串口设置...", delegate { ShowMore(); }));

            ToolStripMenuItem mDrv = new ToolStripMenuItem("驱动");
            mDrv.DropDownItems.Add(MkItem("CP2102 / CP210x 驱动下载（Silicon Labs 官网）", delegate
            {
                OpenUrl("https://www.silabs.com/developer-tools/usb-to-uart-bridge-vcp-drivers");
            }));
            mDrv.DropDownItems.Add(MkItem("CH340 / CH341 驱动下载（沁恒 WCH 官网）", delegate
            {
                OpenUrl("https://www.wch.cn/downloads/CH341SER_EXE.html");
            }));
            mDrv.DropDownItems.Add(new ToolStripSeparator());
            mDrv.DropDownItems.Add(MkItem("打开设备管理器（看端口号 / 查驱动）", delegate { OpenDevMgr(); }));

            ToolStripMenuItem mHelp = new ToolStripMenuItem("帮助");
            mHelp.DropDownItems.Add(MkItem("驱动下载说明...", delegate
            {
                MessageBox.Show(
                    "串口工具只负责收发数据，USB 转串口的驱动要单独装。\n\n" +
                    "· CP2102 / CP2104 / CP2108（Silicon Labs）\n  菜单 驱动 → CP2102 / CP210x 驱动下载\n" +
                    "· CH340 / CH341（沁恒 WCH）\n  菜单 驱动 → CH340 / CH341 驱动下载\n\n" +
                    "装完在设备管理器里应该能看到“USB-SERIAL CH340 (COM5)”这种带括号的项，\n" +
                    "括号里的 COM 号就是本程序端口号下拉框里的那一项。",
                    "驱动下载说明", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }));
            mHelp.DropDownItems.Add(MkItem("关于", delegate { ShowAbout(); }));

            mnu.Items.Add(mPort);
            mnu.Items.Add(mSet);
            mnu.Items.Add(mView);
            mnu.Items.Add(mSend);
            mnu.Items.Add(mTool);
            mnu.Items.Add(mDrv);
            mnu.Items.Add(mHelp);
            MainMenuStrip = mnu;

            // ---------------- 底部容器（随窗口底边固定） ----------------
            pBottom = new Panel();
            pBottom.Dock = DockStyle.Bottom;
            pBottom.Height = 200;
            pBottom.BackColor = SystemColors.Control;

            // ---------------- 接收区 ----------------
            txtRx = new TextBox();
            txtRx.Multiline = true;
            txtRx.ScrollBars = ScrollBars.Vertical;
            txtRx.WordWrap = true;
            txtRx.ReadOnly = true;
            txtRx.BackColor = Color.White;
            txtRx.ForeColor = Color.FromArgb(20, 20, 20);
            txtRx.BorderStyle = BorderStyle.FixedSingle;
            txtRx.Font = new Font("宋体", 9F);
            txtRx.SetBounds(6, 28, W - 12, H - 200 - 34);
            txtRx.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

            // ---------------- 第 1 行：文件与窗口 ----------------
            int x = 6;
            Button bClear = Btn("清除窗口", delegate { ClearRx(); });
            bClear.SetBounds(x, r1, 62, 24); x += 66;

            Button bOpenFile = Btn("打开文件", delegate { OpenSendFile(); });
            bOpenFile.SetBounds(x, r1, 62, 24); x += 66;

            txtFile = new TextBox();
            txtFile.Font = new Font("宋体", 9F);
            txtFile.ReadOnly = true;
            txtFile.BackColor = Color.White;
            txtFile.BorderStyle = BorderStyle.FixedSingle;
            txtFile.SetBounds(x, r1 + 2, 226, 20); x += 230;

            Button bSendFile = Btn("发送文件", delegate { SendFile(); });
            bSendFile.SetBounds(x, r1, 62, 24); x += 66;

            Button bStop = Btn("停止", delegate { StopAll(); });
            bStop.SetBounds(x, r1, 44, 24); x += 48;

            Button bClearTx = Btn("清发送区", delegate { txtTx.Clear(); });
            bClearTx.SetBounds(x, r1, 64, 24); x += 72;

            chkTop = Chk("最前", delegate { TopMost = chkTop.Checked; });
            chkTop.SetBounds(x, r1 + 3, 50, 20); x += 52;

            Button bFont = Btn("字体", delegate { PickFont(); });
            bFont.SetBounds(x, r1, 44, 24); x += 50;

            Button bSaveCfg = Btn("保存参数", delegate { SaveCfgClick(); });
            bSaveCfg.SetBounds(x, r1, 62, 24); x += 66;

            Button bExt = Btn("扩展", delegate { ShowArray(); });
            bExt.SetBounds(W - 50, r1, 44, 24);
            bExt.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;

            // ---------------- 第 2 行：端口与显示 ----------------
            x = 6;
            Label lPort = Lab("端口号");
            lPort.SetBounds(x, r2 + 4, 44, 20); x += 46;

            cbPort = new ComboBox();
            cbPort.Font = new Font("宋体", 9F);
            cbPort.DropDownStyle = ComboBoxStyle.DropDown;
            cbPort.SetBounds(x, r2 + 1, 132, 22); x += 136;

            Button bRefresh = Btn("刷新", delegate { RefreshPorts(); });
            bRefresh.SetBounds(x, r2, 40, 24); x += 44;

            btnOpen = Btn("打开串口", delegate { TogglePort(); });
            btnOpen.SetBounds(x, r2, 68, 24); x += 74;

            chkHexShow = Chk("HEX显示", delegate { Rerender(); });
            chkHexShow.SetBounds(x, r2 + 3, 74, 20); x += 76;

            Button bSaveRx = Btn("保存数据", delegate { SaveRx(); });
            bSaveRx.SetBounds(x, r2, 62, 24); x += 66;

            chkToFile = Chk("接收数据到文件", delegate { ToggleRxFile(); });
            chkToFile.SetBounds(x, r2 + 3, 108, 20); x += 110;

            chkHexSend = Chk("HEX发送", delegate { });
            chkHexSend.SetBounds(x, r2 + 3, 74, 20); x += 78;

            Label lTimer = Lab("定时发送");
            lTimer.SetBounds(x, r2 + 4, 56, 20); x += 58;

            txtInterval = new TextBox();
            txtInterval.Font = new Font("宋体", 9F);
            txtInterval.Text = "1000";
            txtInterval.BorderStyle = BorderStyle.FixedSingle;
            txtInterval.TextAlign = HorizontalAlignment.Center;
            txtInterval.SetBounds(x, r2 + 2, 40, 20); x += 42;

            Label lMs = Lab("ms/次");
            lMs.SetBounds(x, r2 + 4, 42, 20); x += 44;

            Button bCrlf = null;

            // ---------------- 第 3 行：显示与编码 ----------------
            x = 6;
            Button bMore = Btn("更多串口设置", delegate { ShowMore(); });
            bMore.SetBounds(x, r3, 86, 24); x += 90;

            Label lTo = Lab("超时");
            lTo.SetBounds(x, r3 + 4, 32, 20); x += 34;

            Label lTimeout = Lab(readTimeout.ToString());
            lblTimeout = lTimeout;
            lTimeout.SetBounds(x, r3 + 4, 34, 20); x += 36;

            chkTs = Chk("加时间戳和分包显示", delegate { Rerender(); });
            chkTs.SetBounds(x, r3 + 3, 126, 20); x += 130;

            chkWrap = Chk("自动换行", delegate { txtRx.WordWrap = chkWrap.Checked; Rerender(); });
            chkWrap.Checked = true;
            chkWrap.SetBounds(x, r3 + 3, 74, 20); x += 78;

            Label lEnc = Lab("编码");
            lEnc.SetBounds(x, r3 + 4, 32, 20); x += 34;

            cbEnc = new ComboBox();
            cbEnc.Font = new Font("宋体", 9F);
            cbEnc.DropDownStyle = ComboBoxStyle.DropDownList;
            cbEnc.Items.AddRange(EncNames);
            cbEnc.SelectedIndex = 0;
            cbEnc.SetBounds(x, r3 + 1, 78, 22); x += 82;

            chkCrlf = Chk("加回车换行", delegate { });
            chkCrlf.SetBounds(x, r3 + 3, 84, 20); x += 88;

            btnTimer = Btn("定时启动", delegate { ToggleTimer(); });
            btnTimer.SetBounds(W - 74, r3, 68, 24);
            btnTimer.Anchor = AnchorStyles.Bottom | AnchorStyles.Right;

            // ---------------- 第 4 行：串口参数 ----------------
            x = 6;
            Label lBaud = Lab("波特率：");
            lBaud.SetBounds(x, r4 + 4, 52, 20); x += 54;

            cbBaud = new ComboBox();
            cbBaud.Font = new Font("宋体", 9F);
            cbBaud.Items.AddRange(BaudList);
            cbBaud.Text = "115200";
            cbBaud.SetBounds(x, r4 + 1, 74, 22); x += 78;

            Label lPar = Lab("校验");
            lPar.SetBounds(x, r4 + 4, 32, 20); x += 34;

            cbParity = new ComboBox();
            cbParity.Font = new Font("宋体", 9F);
            cbParity.DropDownStyle = ComboBoxStyle.DropDownList;
            cbParity.Items.AddRange(new object[] { "None", "Odd", "Even", "Mark", "Space" });
            cbParity.SelectedIndex = 0;
            cbParity.SetBounds(x, r4 + 1, 58, 22); x += 62;

            Label lData = Lab("数据");
            lData.SetBounds(x, r4 + 4, 32, 20); x += 34;

            cbData = new ComboBox();
            cbData.Font = new Font("宋体", 9F);
            cbData.DropDownStyle = ComboBoxStyle.DropDownList;
            cbData.Items.AddRange(new object[] { "5", "6", "7", "8" });
            cbData.SelectedIndex = 3;
            cbData.SetBounds(x, r4 + 1, 36, 22); x += 40;

            Label lStop = Lab("停止");
            lStop.SetBounds(x, r4 + 4, 32, 20); x += 34;

            cbStop = new ComboBox();
            cbStop.Font = new Font("宋体", 9F);
            cbStop.DropDownStyle = ComboBoxStyle.DropDownList;
            cbStop.Items.AddRange(new object[] { "1", "1.5", "2" });
            cbStop.SelectedIndex = 0;
            cbStop.SetBounds(x, r4 + 1, 42, 22); x += 46;

            chkDtr = Chk("DTR", delegate { ApplyLines(); });
            chkDtr.SetBounds(x, r4 + 3, 50, 20); x += 52;

            chkRts = Chk("RTS", delegate { ApplyLines(); });
            chkRts.SetBounds(x, r4 + 3, 50, 20); x += 54;

            lHint = Lab("");
            lHint.SetBounds(x + 4, r4 + 4, 150, 20);
            UpdateAutoReHint();

            // ---------------- 发送区 ----------------
            btnSend = Btn("发  送", delegate { DoSend(); });
            btnSend.Font = new Font("宋体", 10F);
            btnSend.SetBounds(6, rTx, 66, 74);
            btnSend.Anchor = AnchorStyles.Bottom | AnchorStyles.Left;

            txtTx = new TextBox();
            txtTx.Multiline = true;
            txtTx.ScrollBars = ScrollBars.Vertical;
            txtTx.WordWrap = true;
            txtTx.BackColor = Color.White;
            txtTx.ForeColor = Color.FromArgb(20, 20, 20);
            txtTx.BorderStyle = BorderStyle.FixedSingle;
            txtTx.Font = new Font("宋体", 9F);
            txtTx.SetBounds(78, rTx, W - 84, 74);
            txtTx.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            txtTx.KeyDown += OnTxKeyDown;

            // ---------------- 状态栏 ----------------
            Panel pStatus = new Panel();
            pStatus.BorderStyle = BorderStyle.Fixed3D;
            pStatus.SetBounds(0, 180, W, 20);
            pStatus.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;

            lblCnt = Lab("S:0  R:0");
            lblCnt.SetBounds(6, 1, 200, 16);

            lblStatus = Lab("未打开串口");
            lblStatus.TextAlign = ContentAlignment.MiddleRight;
            lblStatus.SetBounds(W - 360, 1, 350, 16);
            lblStatus.Anchor = AnchorStyles.Top | AnchorStyles.Right;

            pStatus.Controls.Add(lblCnt);
            pStatus.Controls.Add(lblStatus);

            Controls.Add(txtRx);
            pBottom.Controls.Add(bClear);
            pBottom.Controls.Add(bOpenFile);
            pBottom.Controls.Add(txtFile);
            pBottom.Controls.Add(bSendFile);
            pBottom.Controls.Add(bStop);
            pBottom.Controls.Add(bClearTx);
            pBottom.Controls.Add(chkTop);
            pBottom.Controls.Add(bFont);
            pBottom.Controls.Add(bSaveCfg);
            pBottom.Controls.Add(bExt);
            pBottom.Controls.Add(lPort);
            pBottom.Controls.Add(cbPort);
            pBottom.Controls.Add(bRefresh);
            pBottom.Controls.Add(btnOpen);
            pBottom.Controls.Add(chkHexShow);
            pBottom.Controls.Add(bSaveRx);
            pBottom.Controls.Add(chkToFile);
            pBottom.Controls.Add(chkHexSend);
            pBottom.Controls.Add(lTimer);
            pBottom.Controls.Add(txtInterval);
            pBottom.Controls.Add(lMs);
            pBottom.Controls.Add(chkCrlf);
            pBottom.Controls.Add(bMore);
            pBottom.Controls.Add(lTo);
            pBottom.Controls.Add(lTimeout);
            pBottom.Controls.Add(chkTs);
            pBottom.Controls.Add(chkWrap);
            pBottom.Controls.Add(lEnc);
            pBottom.Controls.Add(cbEnc);
            pBottom.Controls.Add(btnTimer);
            pBottom.Controls.Add(lBaud);
            pBottom.Controls.Add(cbBaud);
            pBottom.Controls.Add(lPar);
            pBottom.Controls.Add(cbParity);
            pBottom.Controls.Add(lData);
            pBottom.Controls.Add(cbData);
            pBottom.Controls.Add(lStop);
            pBottom.Controls.Add(cbStop);
            pBottom.Controls.Add(chkDtr);
            pBottom.Controls.Add(chkRts);
            pBottom.Controls.Add(lHint);
            pBottom.Controls.Add(btnSend);
            pBottom.Controls.Add(txtTx);
            pBottom.Controls.Add(pStatus);
            Controls.Add(mnu);

            Controls.Add(pBottom);
            ResumeLayout(false);
            PerformLayout();
        }

        void OpenUrl(string url)
        {
            try
            {
                System.Diagnostics.Process.Start(url);
            }
            catch (Exception ex)
            {
                MessageBox.Show("无法打开浏览器，请手动访问：\r\n" + url + "\r\n\r\n" + ex.Message,
                    "COMPad", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        void OpenDevMgr()
        {
            try { System.Diagnostics.Process.Start("devmgmt.msc"); }
            catch (Exception ex) { MessageBox.Show("无法打开设备管理器：" + ex.Message, "COMPad"); }
        }

        public void DumpMenu(StringBuilder rep)
        {
            if (MainMenuStrip == null) return;
            foreach (ToolStripItem it in MainMenuStrip.Items)
            {
                ToolStripMenuItem m = it as ToolStripMenuItem;
                if (m == null) continue;
                rep.Append(m.Text + ":");
                foreach (ToolStripItem c in m.DropDownItems)
                {
                    ToolStripMenuItem cm = c as ToolStripMenuItem;
                    if (cm != null && cm.DropDownItems.Count > 0)
                    {
                        rep.Append(" [" + cm.Text + " ->");
                        foreach (ToolStripItem g in cm.DropDownItems)
                        {
                            ToolStripMenuItem gm = g as ToolStripMenuItem;
                            rep.Append(" " + (gm == null ? "-" : gm.Text));
                        }
                        rep.Append(" ]");
                    }
                    else rep.Append(" " + (cm == null ? "-" : cm.Text));
                }
                rep.AppendLine();
            }
        }

        void UpdateAutoReHint()
        {
            if (lHint == null) return;
            lHint.Text = autoReconnect ? "插拔自动重连已开启" : "插拔自动重连已关闭";
            lHint.ForeColor = autoReconnect ? Color.Gray : Color.FromArgb(176, 48, 48);
        }

        public int CountOverlaps(StringBuilder rep)
        {
            return CountIn(this, rep);
        }

        int CountIn(Control parent, StringBuilder rep)
        {
            int bad = 0;
            List<Control> cs = new List<Control>();
            foreach (Control c in parent.Controls)
            {
                if (c is MenuStrip) continue;
                if (c.Width <= 0 || c.Height <= 0) continue;
                cs.Add(c);
            }
            for (int i = 0; i < cs.Count; i++)
            {
                for (int j = i + 1; j < cs.Count; j++)
                {
                    if (!cs[i].Bounds.IntersectsWith(cs[j].Bounds)) continue;
                    bad++;
                    rep.AppendLine("重叠: [" + cs[i].Text + "] " + cs[i].Bounds.ToString()
                        + "  x  [" + cs[j].Text + "] " + cs[j].Bounds.ToString());
                }
            }
            foreach (Control c in parent.Controls) bad += CountIn(c, rep);
            return bad;
        }

        void SaveCfgClick()
        {
            SaveIni();
            lblStatus.Text = "参数已保存到 ini";
        }
        void PickFont()
        {
            FontDialog fd = new FontDialog();
            fd.Font = txtRx.Font;
            if (fd.ShowDialog(this) == DialogResult.OK)
            {
                txtRx.Font = fd.Font;
                txtTx.Font = fd.Font;
            }
        }

        void ShowMore()
        {
            MoreForm f = new MoreForm(readTimeout, writeTimeout);
            if (f.ShowDialog(this) == DialogResult.OK)
            {
                readTimeout = f.ReadMs;
                writeTimeout = f.WriteMs;
                if (lblTimeout != null) lblTimeout.Text = readTimeout.ToString();
                lblStatus.Text = "超时已设为 读" + readTimeout + "ms / 写" + writeTimeout + "ms";
            }
        }

        void ShowArray()
        {
            ArrayForm f = new ArrayForm();
            f.Show(this);
        }

        void ShowAbout()
        {
            MessageBox.Show(
                "SSCOM 布局 · UTF-8 版串口调试助手  v1.0\r\n\r\n" +
                "· 界面按 SSCOM 5.13.1 重排\r\n" +
                "· 收发编码可选：UTF-8 / GBK / GB18030 / Big5 / ASCII / Latin-1\r\n" +
                "· 切换编码后历史数据自动按新编码重显\r\n" +
                "· 参数退出自动保存，下次启动恢复",
                "关于", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }

        // ---------------- 串口 ----------------
        void RefreshPorts()
        {
            string keep = cbPort.Text;
            cbPort.Items.Clear();
            try
            {
                string[] names = SerialPort.GetPortNames();
                Array.Sort(names);
                foreach (string n in names) cbPort.Items.Add(n);
            }
            catch { }
            if (keep.Length > 0) cbPort.Text = keep;
            else if (cbPort.Items.Count > 0) cbPort.SelectedIndex = 0;
        }

        static Parity ParityOf(string s)
        {
            if (s == "Odd") return Parity.Odd;
            if (s == "Even") return Parity.Even;
            if (s == "Mark") return Parity.Mark;
            if (s == "Space") return Parity.Space;
            return Parity.None;
        }

        static StopBits StopOf(string s)
        {
            if (s == "1.5") return StopBits.OnePointFive;
            if (s == "2") return StopBits.Two;
            return StopBits.One;
        }

        void TogglePort()
        {
            if (sp != null && sp.IsOpen) ClosePort();
            else OpenPort();
        }

        void OpenPort()
        {
            string name = cbPort.Text.Trim();
            if (name.Length == 0)
            {
                MessageBox.Show("请先选择或输入串口号（如 COM3）", "提示");
                return;
            }
            int baud;
            if (!int.TryParse(cbBaud.Text.Trim(), out baud))
            {
                MessageBox.Show("波特率必须是数字", "提示");
                return;
            }
            int bits = int.Parse(cbData.Text);
            Parity par = ParityOf(cbParity.Text);
            StopBits sb = StopOf(cbStop.Text);
            try
            {
                sp = new SerialPort(name, baud, par, bits, sb);
                sp.ReadTimeout = readTimeout;
                sp.WriteTimeout = writeTimeout;
                sp.DataReceived += OnDataReceived;
                sp.Open();
                sp.DtrEnable = chkDtr.Checked;
                sp.RtsEnable = chkRts.Checked;
                sendStop = false;
                btnOpen.Text = "关闭串口";
                lblStatus.Text = name + "  " + baud + " " + bits + par.ToString().Substring(0, 1) + cbStop.Text + "  已打开";
                wantOpen = true;
                wantPort = name;
                wantDesc = PortDescOf(name);
            }
            catch (Exception ex)
            {
                sp = null;
                MessageBox.Show("打开串口失败：\r\n" + name + "\r\n\r\n" + ex.Message, "错误");
            }
        }

        void ClosePort()
        {
            wantOpen = false;
            sendStop = true;
            StopTimer();
            try
            {
                if (sp != null)
                {
                    sp.DataReceived -= OnDataReceived;
                    if (sp.IsOpen) sp.Close();
                    sp.Dispose();
                }
            }
            catch { }
            sp = null;
            btnOpen.Text = "打开串口";
            lblStatus.Text = "未打开串口";
        }

        // ---------- 插拔自动重连 ----------
        static string[] SafePorts()
        {
            try { return SerialPort.GetPortNames(); }
            catch { return new string[0]; }
        }

        static string PortDescOf(string port)
        {
            try
            {
                ManagementObjectSearcher se = new ManagementObjectSearcher(
                    "SELECT Name FROM Win32_PnPEntity WHERE Name LIKE '%(" + port + ")%'");
                foreach (ManagementObject mo in se.Get())
                {
                    string nm = Convert.ToString(mo["Name"]);
                    int i = nm.LastIndexOf("(" + port + ")", StringComparison.OrdinalIgnoreCase);
                    if (i > 0) return nm.Substring(0, i).Trim();
                }
            }
            catch { }
            return "";
        }

        string FindPortByDesc(string[] names)
        {
            if (wantDesc.Length == 0) return "";
            try
            {
                ManagementObjectSearcher se = new ManagementObjectSearcher(
                    "SELECT Name FROM Win32_PnPEntity WHERE Name LIKE '%(COM%'");
                foreach (ManagementObject mo in se.Get())
                {
                    string nm = Convert.ToString(mo["Name"]);
                    if (nm.IndexOf(wantDesc, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    int i = nm.LastIndexOf("(COM", StringComparison.OrdinalIgnoreCase);
                    if (i < 0) continue;
                    int j = nm.IndexOf(")", i);
                    if (j < 0) continue;
                    string p = nm.Substring(i + 1, j - i - 1).Trim();
                    if (Array.IndexOf(names, p) >= 0) return p;
                }
            }
            catch { }
            return "";
        }

        void Log(string s)
        {
            try
            {
                string line = "[" + DateTime.Now.ToString("HH:mm:ss.fff") + "] " + s + "\r\n";
                AppendRx(line);
            }
            catch { }
        }

        void MarkLost()
        {
            string old = wantPort;
            try
            {
                if (sp != null)
                {
                    try { sp.DataReceived -= OnDataReceived; } catch { }
                    try { if (sp.IsOpen) sp.Close(); } catch { }
                    try { sp.Dispose(); } catch { }
                }
            }
            catch { }
            sp = null;
            if (btnOpen != null) btnOpen.Text = "打开串口";
            string tail = autoReconnect ? "，等待重新插入…" : "";
            if (lblStatus != null) lblStatus.Text = old + " 已断开" + tail;
            Log("串口 " + old + " 已断开" + (autoReconnect ? "，正在等待重新接入" : ""));
        }

        bool Reopen(string name)
        {
            int baud;
            if (!int.TryParse(cbBaud.Text.Trim(), out baud)) baud = 115200;
            int bits = 8;
            try { bits = int.Parse(cbData.Text); } catch { }
            Parity par = ParityOf(cbParity.Text);
            StopBits sb = StopOf(cbStop.Text);
            try
            {
                SerialPort s2 = new SerialPort(name, baud, par, bits, sb);
                s2.ReadTimeout = readTimeout;
                s2.WriteTimeout = writeTimeout;
                s2.DataReceived += OnDataReceived;
                s2.Open();
                s2.DtrEnable = chkDtr.Checked;
                s2.RtsEnable = chkRts.Checked;
                sp = s2;
                sendStop = false;
                wantPort = name;
                wantDesc = PortDescOf(name);
                if (btnOpen != null) btnOpen.Text = "关闭串口";
                if (lblStatus != null)
                    lblStatus.Text = name + "  " + baud + " " + bits + par.ToString().Substring(0, 1) + cbStop.Text + "  已自动重连";
                RefreshPorts();
                cbPort.Text = name;
                Log("检测到 " + name + " 重新接入，已自动连接 (" + baud + "bps)");
                return true;
            }
            catch { return false; }
        }

        void WatchTick(object sender, EventArgs e)
        {
            if (inWatch) return;
            inWatch = true;
            try
            {
                string[] names = SafePorts();
                if (sp != null && sp.IsOpen)
                {
                    if (wantPort.Length > 0 && Array.IndexOf(names, wantPort) < 0) MarkLost();
                    return;
                }
                if (!wantOpen || !autoReconnect) return;
                string target = "";
                if (wantPort.Length > 0 && Array.IndexOf(names, wantPort) >= 0)
                {
                    target = wantPort;
                }
                else
                {
                    tickCount++;
                    if (tickCount % 4 == 0) target = FindPortByDesc(names);
                }
                if (target.Length == 0) return;
                Reopen(target);
            }
            catch { }
            finally { inWatch = false; }
        }
        void ApplyLines()
        {
            try
            {
                if (sp != null && sp.IsOpen)
                {
                    sp.DtrEnable = chkDtr.Checked;
                    sp.RtsEnable = chkRts.Checked;
                }
            }
            catch { }
        }

        void OnDataReceived(object sender, SerialDataReceivedEventArgs e)
        {
            try
            {
                int n = sp.BytesToRead;
                if (n <= 0) return;
                byte[] buf = new byte[n];
                int got = sp.Read(buf, 0, n);
                if (got <= 0) return;
                if (got != n)
                {
                    byte[] b2 = new byte[got];
                    Array.Copy(buf, b2, got);
                    buf = b2;
                }
                if (IsDisposed) return;
                DateTime at = DateTime.Now;
                BeginInvoke(new Action<byte[], DateTime>(HandleRx), new object[] { buf, at });
            }
            catch { }
        }

        void HandleRx(byte[] data, DateTime at)
        {
            if (!tsPerLine)
            {
                List<byte[]> one = new List<byte[]>();
                one.Add(data);
                EmitBatch(one, at);
                return;
            }
            List<byte[]> lines = new List<byte[]>();
            int start = 0;
            for (int i = 0; i < data.Length; i++)
            {
                if (data[i] != 10) continue;
                int pre = lineBuf.Count;
                int len = i - start + 1;
                byte[] line = new byte[pre + len];
                if (pre > 0) lineBuf.CopyTo(line, 0);
                lineBuf.Clear();
                Array.Copy(data, start, line, pre, len);
                start = i + 1;
                lines.Add(line);
            }
            if (start < data.Length)
            {
                for (int i = start; i < data.Length; i++) lineBuf.Add(data[i]);
                if (lineBuf.Count > 8192)
                {
                    lines.Add(lineBuf.ToArray());
                    lineBuf.Clear();
                }
                else if (tFlush != null) { tFlush.Stop(); tFlush.Start(); }
            }
            if (lines.Count > 0) EmitBatch(lines, at);
        }

        void FlushPending()
        {
            if (lineBuf.Count == 0) return;
            byte[] d = lineBuf.ToArray();
            lineBuf.Clear();
            List<byte[]> one = new List<byte[]>();
            one.Add(d);
            EmitBatch(one, DateTime.Now);
        }

        void EmitBatch(List<byte[]> items, DateTime at)
        {
            StringBuilder sb = new StringBuilder();
            bool overflow = false;
            for (int i = 0; i < items.Count; i++)
            {
                packets.Add(new Packet(at, items[i]));
                rxTotal += items[i].Length;
                if (packets.Count > 20000) { overflow = true; continue; }
                sb.Append(Format(at, items[i]));
            }
            if (overflow)
            {
                packets.RemoveRange(0, packets.Count - 20000);
                Rerender();
            }
            else if (sb.Length > 0)
            {
                string s = sb.ToString();
                AppendRx(s);
                if (rxWriter != null)
                {
                    try { rxWriter.Write(s); rxWriter.Flush(); }
                    catch { }
                }
            }
            UpdateCnt();
        }

        void AppendRx(string s)
        {
            if (txtRx.TextLength > 1500000)
            {
                string all = txtRx.Text;
                int cut = all.Length - 1000000;
                int nl = all.IndexOf('\n', cut);
                if (nl > 0) cut = nl + 1;
                txtRx.Text = all.Substring(cut);
            }
            txtRx.AppendText(s);
            txtRx.SelectionStart = txtRx.TextLength;
            txtRx.ScrollToCaret();
        }

        Encoding GetEnc()
        {
            string n = cbEnc.SelectedItem == null ? "UTF-8" : cbEnc.SelectedItem.ToString();
            try
            {
                if (n == "UTF-8") return new UTF8Encoding(false);
                if (n == "GBK") return Encoding.GetEncoding(936);
                if (n == "GB18030") return Encoding.GetEncoding(54936);
                if (n == "GB2312") return Encoding.GetEncoding(936);
                if (n == "Big5") return Encoding.GetEncoding(950);
                if (n == "UTF-16LE") return Encoding.Unicode;
                if (n == "ASCII") return Encoding.ASCII;
                if (n == "Latin-1") return Encoding.GetEncoding(28591);
            }
            catch { }
            return new UTF8Encoding(false);
        }

        string Format(DateTime t, byte[] d)
        {
            string body;
            if (chkHexShow.Checked)
            {
                StringBuilder sb = new StringBuilder(d.Length * 3 + 1);
                for (int i = 0; i < d.Length; i++)
                {
                    sb.Append(d[i].ToString("X2"));
                    sb.Append(' ');
                }
                body = sb.ToString();
            }
            else
            {
                body = GetEnc().GetString(d);
            }
            if (chkTs.Checked)
            {
                string stamp = "[" + t.ToString("HH:mm:ss.fff") + "] ";
                if (tsPerLine && !chkHexShow.Checked && body.IndexOf('\n') >= 0) body = StampLines(body, stamp);
                else body = stamp + body;
            }
            return body;
        }

        string StampLines(string s, string stamp)
        {
            string[] parts = s.Replace("\r\n", "\n").Split('\n');
            StringBuilder sb = new StringBuilder();
            int n = parts.Length;
            bool tailNl = (n > 0 && parts[n - 1].Length == 0);
            int use = tailNl ? n - 1 : n;
            for (int i = 0; i < use; i++)
            {
                if (i > 0) sb.Append("\r\n");
                sb.Append(stamp).Append(parts[i]);
            }
            if (tailNl) sb.Append("\r\n");
            return sb.ToString();
        }

        public string Fmt(string s)
        {
            return Format(DateTime.Now, new UTF8Encoding(false).GetBytes(s));
        }

        public void FeedTest(string s, int delayMs)
        {
            if (delayMs > 0) System.Threading.Thread.Sleep(delayMs);
            HandleRx(new UTF8Encoding(false).GetBytes(s), DateTime.Now);
        }

        public void FlushTest() { FlushPending(); }
        public string DumpRx() { return txtRx.Text; }
        public void ResetRx() { ClearRx(); }

        public void SetTs(bool on)
        {
            chkTs.Checked = on;
        }

        public bool TsLineOn { get { return tsPerLine; } }

        public void SetTsPerLine(bool on)
        {
            tsPerLine = on;
            if (miTsLine != null) miTsLine.Checked = on;
        }

        void Rerender()
        {
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < packets.Count; i++)
            {
                sb.Append(Format(packets[i].T, packets[i].D));
            }
            txtRx.Text = sb.ToString();
            txtRx.SelectionStart = txtRx.TextLength;
            txtRx.ScrollToCaret();
        }

        void ClearRx()
        {
            packets.Clear();
            rxTotal = 0;
            txtRx.Clear();
            UpdateCnt();
        }

        void UpdateCnt()
        {
            lblCnt.Text = "接收 " + rxTotal + " 字节   发送 " + txTotal + " 字节   编码 " + (cbEnc.SelectedItem == null ? "UTF-8" : cbEnc.SelectedItem.ToString());
        }

        void SaveRx()
        {
            SaveFileDialog d = new SaveFileDialog();
            d.Title = "保存接收数据";
            d.Filter = "文本文件(*.txt)|*.txt|所有文件(*.*)|*.*";
            d.FileName = "serial_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt";
            if (d.ShowDialog(this) != DialogResult.OK) return;
            try
            {
                File.WriteAllText(d.FileName, txtRx.Text, new UTF8Encoding(true));
                lblStatus.Text = "已保存: " + Path.GetFileName(d.FileName);
            }
            catch (Exception ex)
            {
                MessageBox.Show("保存失败：" + ex.Message, "错误");
            }
        }

        void ToggleRxFile()
        {
            if (loading) return;
            if (rxWriter != null)
            {
                try { rxWriter.Close(); }
                catch { }
                rxWriter = null;
                lblStatus.Text = "已停止写入接收文件";
                return;
            }
            if (!chkToFile.Checked) return;
            SaveFileDialog d = new SaveFileDialog();
            d.Title = "接收数据实时写入文件";
            d.Filter = "文本文件(*.txt)|*.txt|所有文件(*.*)|*.*";
            d.FileName = "rx_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt";
            if (d.ShowDialog(this) != DialogResult.OK)
            {
                chkToFile.Checked = false;
                return;
            }
            try
            {
                rxWriter = new StreamWriter(d.FileName, true, new UTF8Encoding(false));
                rxWriter.AutoFlush = true;
                lblStatus.Text = "接收数据写入: " + Path.GetFileName(d.FileName);
            }
            catch (Exception ex)
            {
                chkToFile.Checked = false;
                MessageBox.Show("打开文件失败：" + ex.Message, "错误");
            }
        }

        // ---------------- 发送 ----------------
        void OnTxKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Control && e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                DoSend();
            }
        }

        byte[] EncodeSend(string text)
        {
            if (text == null) return null;
            byte[] data;
            if (chkHexSend.Checked)
            {
                string raw = text.Replace(",", " ").Replace("0x", " ").Replace("0X", " ");
                string[] toks = raw.Split(new char[] { ' ', '\r', '\n', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                List<byte> outs = new List<byte>();
                for (int i = 0; i < toks.Length; i++)
                {
                    string t = toks[i];
                    if (t.Length % 2 == 1) t = "0" + t;
                    try
                    {
                        for (int k = 0; k < t.Length; k += 2)
                        {
                            outs.Add(Convert.ToByte(t.Substring(k, 2), 16));
                        }
                    }
                    catch
                    {
                        MessageBox.Show("HEX发送无法解析: " + toks[i], "提示");
                        return null;
                    }
                }
                data = outs.ToArray();
                return data;
            }
            data = GetEnc().GetBytes(text);
            if (chkCrlf.Checked)
            {
                byte[] crlf = new byte[] { 13, 10 };
                byte[] all = new byte[data.Length + 2];
                Array.Copy(data, all, data.Length);
                Array.Copy(crlf, 0, all, data.Length, 2);
                data = all;
            }
            return data;
        }

        void DoSend()
        {
            if (sp == null || !sp.IsOpen)
            {
                lblStatus.Text = "串口未打开，无法发送";
                return;
            }
            string text = txtTx.Text;
            if (text.Length == 0) return;
            byte[] data = EncodeSend(text);
            if (data == null || data.Length == 0) return;
            WriteBytes(data);
        }

        void WriteBytes(byte[] data)
        {
            try
            {
                sp.Write(data, 0, data.Length);
                txTotal += data.Length;
                UpdateCnt();
            }
            catch (Exception ex)
            {
                lblStatus.Text = "发送失败: " + ex.Message;
            }
        }

        void OpenSendFile()
        {
            OpenFileDialog d = new OpenFileDialog();
            d.Title = "打开文件";
            d.Filter = "所有文件(*.*)|*.*";
            if (d.ShowDialog(this) != DialogResult.OK) return;
            filePath = d.FileName;
            sendStop = false;
            try
            {
                byte[] raw = File.ReadAllBytes(filePath);
                string txt;
                try { txt = GetEnc().GetString(raw); }
                catch { txt = Encoding.GetEncoding(28591).GetString(raw); }
                txtTx.Text = txt;
                txtFile.Text = filePath;
                lblStatus.Text = "已打开 " + Path.GetFileName(filePath) + "（" + raw.Length + " 字节），点“发送文件”发送原始数据";
            }
            catch (Exception ex)
            {
                MessageBox.Show("打开失败：" + ex.Message, "错误");
            }
        }

        void SendFile()
        {
            if (sp == null || !sp.IsOpen)
            {
                lblStatus.Text = "串口未打开，无法发送文件";
                return;
            }
            if (filePath == null || !File.Exists(filePath))
            {
                lblStatus.Text = "请先点“打开文件”选择要发送的文件";
                return;
            }
            sendStop = false;
            string path = filePath;
            Thread th = new Thread(new ThreadStart(delegate
            {
                try
                {
                    using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read))
                    {
                        byte[] buf = new byte[1024];
                        while (!sendStop)
                        {
                            int n = fs.Read(buf, 0, buf.Length);
                            if (n <= 0) break;
                            sp.Write(buf, 0, n);
                            Interlocked.Add(ref txTotal, n);
                            BeginInvoke(new Action(UpdateCnt), new object[0]);
                            Thread.Sleep(20);
                        }
                    }
                    BeginInvoke(new Action(delegate { lblStatus.Text = "文件发送完成"; }), new object[0]);
                }
                catch (Exception ex)
                {
                    string msg = ex.Message;
                    BeginInvoke(new Action(delegate { lblStatus.Text = "发送文件失败: " + msg; }), new object[0]);
                }
            }));
            th.IsBackground = true;
            th.Start();
        }

        void ToggleTimer()
        {
            if (sendTimer != null && sendTimer.Enabled)
            {
                StopTimer();
                return;
            }
            int interval;
            if (!int.TryParse(txtInterval.Text.Trim(), out interval) || interval < 10)
            {
                MessageBox.Show("定时发送间隔必须是数字(ms)，且不小于 10", "提示");
                return;
            }
            sendTimer = new System.Windows.Forms.Timer();
            sendTimer.Interval = interval;
            sendTimer.Tick += delegate { DoSend(); };
            sendTimer.Start();
            btnTimer.Text = "停止";
        }

        void StopTimer()
        {
            if (sendTimer != null)
            {
                sendTimer.Stop();
                sendTimer.Dispose();
                sendTimer = null;
            }
            if (btnTimer != null) btnTimer.Text = "启动";
        }

        void StopAll()
        {
            sendStop = true;
            StopTimer();
            lblStatus.Text = "已停止";
        }

        // ---------------- 多条字符串 ----------------
        void OpenMulti()
        {
            if (multiForm == null || multiForm.IsDisposed)
            {
                multiForm = new MultiForm();
                multiForm.Lb.DoubleClick += delegate { SendMulti(); };
                multiForm.BtnSend.Click += delegate { SendMulti(); };
                multiForm.BtnAdd.Click += delegate { AddMulti(); };
                multiForm.BtnDel.Click += delegate { DelMulti(); };
                foreach (string s in multiList) multiForm.Lb.Items.Add(s);
            }
            multiForm.Show();
            multiForm.BringToFront();
        }

        List<string> multiList = new List<string>();

        void SendMulti()
        {
            if (multiForm == null) return;
            if (multiForm.Lb.SelectedIndex < 0) return;
            if (sp == null || !sp.IsOpen)
            {
                lblStatus.Text = "串口未打开，无法发送";
                return;
            }
            string s = multiForm.Lb.Items[multiForm.Lb.SelectedIndex].ToString();
            byte[] data = EncodeSend(s);
            if (data != null && data.Length > 0) WriteBytes(data);
        }

        void AddMulti()
        {
            string txt = txtTx.Text;
            string[] lines = txt.Replace("\r\n", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                if (lines[i].Trim().Length > 0)
                {
                    multiList.Add(lines[i]);
                    multiForm.Lb.Items.Add(lines[i]);
                }
            }
        }

        void DelMulti()
        {
            int idx = multiForm.Lb.SelectedIndex;
            if (idx < 0) return;
            multiList.RemoveAt(idx);
            multiForm.Lb.Items.RemoveAt(idx);
        }

        // ---------------- 参数 ----------------
        static string B64(string s)
        {
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(s == null ? "" : s));
        }

        static string UnB64(string s)
        {
            try { return Encoding.UTF8.GetString(Convert.FromBase64String(s)); }
            catch { return ""; }
        }

        void SaveIni()
        {
            try
            {
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("port=" + B64(cbPort.Text));
                sb.AppendLine("baud=" + B64(cbBaud.Text));
                sb.AppendLine("parity=" + cbParity.SelectedIndex);
                sb.AppendLine("data=" + cbData.SelectedIndex);
                sb.AppendLine("stop=" + cbStop.SelectedIndex);
                sb.AppendLine("enc=" + cbEnc.SelectedIndex);
                sb.AppendLine("hexshow=" + (chkHexShow.Checked ? 1 : 0));
                sb.AppendLine("ts=" + (chkTs.Checked ? 1 : 0));
                sb.AppendLine("tsline=" + (tsPerLine ? 1 : 0));
                sb.AppendLine("wrap=" + (chkWrap.Checked ? 1 : 0));
                sb.AppendLine("top=" + (chkTop.Checked ? 1 : 0));
                sb.AppendLine("hexsend=" + (chkHexSend.Checked ? 1 : 0));
                sb.AppendLine("crlf=" + (chkCrlf.Checked ? 1 : 0));
                sb.AppendLine("dtr=" + (chkDtr.Checked ? 1 : 0));
                sb.AppendLine("rts=" + (chkRts.Checked ? 1 : 0));
                sb.AppendLine("interval=" + B64(txtInterval.Text));
                sb.AppendLine("text=" + B64(txtTx.Text));
                for (int i = 0; i < multiList.Count; i++)
                {
                    sb.AppendLine("multi=" + B64(multiList[i]));
                }
                sb.AppendLine("autore=" + (autoReconnect ? 1 : 0));
                sb.AppendLine("ver=6");
                File.WriteAllText(iniPath, sb.ToString(), new UTF8Encoding(false));
                lblStatus.Text = "参数已保存";
            }
            catch (Exception ex)
            {
                MessageBox.Show("保存参数失败：" + ex.Message, "错误");
            }
        }

        bool loading = false;

        void LoadIni()
        {
            if (!File.Exists(iniPath)) return;
            loading = true;
            try
            {
                string[] lines = File.ReadAllLines(iniPath, new UTF8Encoding(false));
                int cfgVer = 0;
                multiList.Clear();
                foreach (string line in lines)
                {
                    int p = line.IndexOf('=');
                    if (p <= 0) continue;
                    string k = line.Substring(0, p);
                    string v = line.Substring(p + 1);
                    switch (k)
                    {
                        case "port": cbPort.Text = UnB64(v); break;
                        case "baud": cbBaud.Text = UnB64(v); break;
                        case "parity": cbParity.SelectedIndex = Clamp(int.Parse(v), cbParity.Items.Count); break;
                        case "data": cbData.SelectedIndex = Clamp(int.Parse(v), cbData.Items.Count); break;
                        case "stop": cbStop.SelectedIndex = Clamp(int.Parse(v), cbStop.Items.Count); break;
                        case "enc": cbEnc.SelectedIndex = Clamp(int.Parse(v), cbEnc.Items.Count); break;
                        case "hexshow": chkHexShow.Checked = v == "1"; break;
                        case "ts": chkTs.Checked = v == "1"; break;
                        case "tsline": tsPerLine = v == "1"; if (miTsLine != null) miTsLine.Checked = tsPerLine; break;
                        case "ver": int.TryParse(v, out cfgVer); break;
                        case "wrap": chkWrap.Checked = v == "1"; break;
                        case "top": chkTop.Checked = v == "1"; break;
                        case "hexsend": chkHexSend.Checked = v == "1"; break;
                        case "crlf": chkCrlf.Checked = v == "1"; break;
                        case "dtr": chkDtr.Checked = v == "1"; break;
                        case "rts": chkRts.Checked = v == "1"; break;
                        case "interval": txtInterval.Text = UnB64(v); break;
                        case "text": txtTx.Text = UnB64(v); break;
                        case "multi": multiList.Add(UnB64(v)); break;
                        case "autore":
                            autoReconnect = v == "1";
                            if (miAutoRe != null) miAutoRe.Checked = autoReconnect;
                            UpdateAutoReHint();
                            break;
                    }
                }

                // 老版本 ini 没有 ver 字段，其中的 tsline=0 是当时「默认关」写下的，不代表用户选择，
                // 统一迁移到 v1.6 的新默认（逐行）。要关掉就在菜单里显式取消，之后会写 ver=6。
                if (cfgVer < 6)
                {
                    tsPerLine = true;
                    if (miTsLine != null) miTsLine.Checked = true;
                }
            }
            finally { loading = false; }
        }

        static int Clamp(int v, int count)
        {
            if (v < 0) return 0;
            if (v >= count) return count - 1;
            return v;
        }

        void OnClosing(object sender, FormClosingEventArgs e)
        {
            wantOpen = false;
            if (tWatch != null) tWatch.Stop();
            try { SaveIni(); }
            catch { }
            sendStop = true;
            StopTimer();
            try { if (rxWriter != null) rxWriter.Close(); }
            catch { }
            ClosePort();
        }
    }

    public class MultiForm : Form
    {
        public ListBox Lb;
        public Button BtnAdd, BtnDel, BtnSend;

        public MultiForm()
        {
            Text = "多条字符串（双击发送）";
            ClientSize = new Size(480, 400);
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("Microsoft YaHei UI", 9F);

            Lb = new ListBox();
            Lb.Font = new Font("Consolas", 10F);
            Lb.Dock = DockStyle.Fill;

            Panel p = new Panel();
            p.Dock = DockStyle.Bottom;
            p.Height = 42;

            BtnAdd = new Button();
            BtnAdd.Text = "添加当前发送区";
            BtnAdd.FlatStyle = FlatStyle.System;
            BtnAdd.SetBounds(8, 8, 120, 26);
            BtnDel = new Button();
            BtnDel.Text = "删除选中";
            BtnDel.FlatStyle = FlatStyle.System;
            BtnDel.SetBounds(136, 8, 88, 26);
            BtnSend = new Button();
            BtnSend.Text = "发送选中";
            BtnSend.FlatStyle = FlatStyle.System;
            BtnSend.SetBounds(232, 8, 88, 26);
            p.Controls.Add(BtnAdd);
            p.Controls.Add(BtnDel);
            p.Controls.Add(BtnSend);

            Controls.Add(Lb);
            Controls.Add(p);
        }
    }

    public class MoreForm : Form
    {
        public int ReadMs = 50;
        public int WriteMs = 1000;
        TextBox tr, tw;

        public MoreForm(int r, int w)
        {
            Text = "更多串口设置";
            ClientSize = new Size(300, 152);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("宋体", 9F);

            Label l1 = new Label();
            l1.Text = "读取超时(ms)：";
            l1.SetBounds(14, 18, 100, 18);
            tr = new TextBox();
            tr.SetBounds(118, 16, 80, 20);
            tr.Text = r.ToString();

            Label l2 = new Label();
            l2.Text = "写入超时(ms)：";
            l2.SetBounds(14, 48, 100, 18);
            tw = new TextBox();
            tw.SetBounds(118, 46, 80, 20);
            tw.Text = w.ToString();

            Button ok = new Button();
            ok.Text = "确定";
            ok.FlatStyle = FlatStyle.System;
            ok.SetBounds(78, 92, 70, 26);
            ok.Click += delegate
            {
                int a, b;
                if (!int.TryParse(tr.Text.Trim(), out a) || a < 0)
                {
                    MessageBox.Show("读取超时必须是数字", "提示");
                    return;
                }
                if (!int.TryParse(tw.Text.Trim(), out b) || b < 0)
                {
                    MessageBox.Show("写入超时必须是数字", "提示");
                    return;
                }
                ReadMs = a;
                WriteMs = b;
                DialogResult = DialogResult.OK;
                Close();
            };

            Button cancel = new Button();
            cancel.Text = "取消";
            cancel.FlatStyle = FlatStyle.System;
            cancel.SetBounds(156, 92, 70, 26);
            cancel.DialogResult = DialogResult.Cancel;

            Controls.Add(l1);
            Controls.Add(tr);
            Controls.Add(l2);
            Controls.Add(tw);
            Controls.Add(ok);
            Controls.Add(cancel);
        }
    }

    public class ArrayForm : Form
    {
        TextBox tin, tout;
        RadioButton r8, rgbk;

        public ArrayForm()
        {
            Text = "文本转 C 数组（UTF-8 / GBK）";
            ClientSize = new Size(540, 430);
            StartPosition = FormStartPosition.CenterParent;
            Font = new Font("宋体", 9F);

            Label l1 = new Label();
            l1.Text = "输入文本：";
            l1.SetBounds(10, 8, 100, 18);

            tin = new TextBox();
            tin.Multiline = true;
            tin.ScrollBars = ScrollBars.Vertical;
            tin.BorderStyle = BorderStyle.FixedSingle;
            tin.SetBounds(10, 28, 520, 90);

            r8 = new RadioButton();
            r8.Text = "UTF-8";
            r8.Checked = true;
            r8.SetBounds(10, 126, 70, 20);
            r8.CheckedChanged += delegate { Convert(); };

            rgbk = new RadioButton();
            rgbk.Text = "GBK/GB2312";
            rgbk.SetBounds(86, 126, 100, 20);
            rgbk.CheckedChanged += delegate { Convert(); };

            Button bc = new Button();
            bc.Text = "转换";
            bc.FlatStyle = FlatStyle.System;
            bc.SetBounds(200, 124, 70, 24);
            bc.Click += delegate { Convert(); };

            Button bcopy = new Button();
            bcopy.Text = "复制结果";
            bcopy.FlatStyle = FlatStyle.System;
            bcopy.SetBounds(278, 124, 80, 24);
            bcopy.Click += delegate
            {
                if (tout.Text.Length > 0)
                {
                    Clipboard.SetText(tout.Text);
                    MessageBox.Show("已复制到剪贴板", "提示");
                }
            };

            Label l2 = new Label();
            l2.Text = "输出（可直接贴到代码里）：";
            l2.SetBounds(10, 154, 220, 18);

            tout = new TextBox();
            tout.Multiline = true;
            tout.ScrollBars = ScrollBars.Both;
            tout.WordWrap = false;
            tout.ReadOnly = true;
            tout.BackColor = Color.White;
            tout.BorderStyle = BorderStyle.FixedSingle;
            tout.Font = new Font("Consolas", 9F);
            tout.SetBounds(10, 174, 520, 246);

            Controls.Add(l1);
            Controls.Add(tin);
            Controls.Add(r8);
            Controls.Add(rgbk);
            Controls.Add(bc);
            Controls.Add(bcopy);
            Controls.Add(l2);
            Controls.Add(tout);
        }

        void Convert()
        {
            Encoding enc;
            string name;
            if (rgbk.Checked)
            {
                enc = Encoding.GetEncoding(936);
                name = "GBK";
            }
            else
            {
                enc = new UTF8Encoding(false);
                name = "UTF-8";
            }
            byte[] bs = enc.GetBytes(tin.Text);
            StringBuilder sb = new StringBuilder();
            sb.Append("// ").Append(name).Append("  ").Append(bs.Length).Append(" bytes\r\n");
            sb.Append("const unsigned char str[] = {\r\n    ");
            for (int i = 0; i < bs.Length; i++)
            {
                sb.Append("0x").Append(bs[i].ToString("X2"));
                if (i != bs.Length - 1) sb.Append(", ");
                if ((i + 1) % 16 == 0 && i != bs.Length - 1) sb.Append("\r\n    ");
            }
            sb.Append("\r\n};");
            tout.Text = sb.ToString();
        }
    }
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                MainForm f = new MainForm();
                if (args.Length > 0 && args[0] == "--checklayout")
                {
                    f.Opacity = 0.01;
                    f.Show();
                    Application.DoEvents();
                    StringBuilder rep = new StringBuilder();
                    f.DumpMenu(rep);
                    int bad = f.CountOverlaps(rep);
                    rep.AppendLine("[默认大小] 重叠=" + bad + "  窗口=" + f.ClientSize.ToString());
                    f.WindowState = FormWindowState.Maximized;
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(400);
                    Application.DoEvents();
                    int bad2 = f.CountOverlaps(rep);
                    rep.AppendLine("[最大化] 重叠=" + bad2 + "  窗口=" + f.ClientSize.ToString());
                    rep.AppendLine("[逐行时间戳] " + (f.TsLineOn ? "开" : "关"));
                    System.IO.File.WriteAllText(
                        System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.ExecutablePath), "layout_check.txt"),
                        rep.ToString(), new UTF8Encoding(false));
                    f.Close();
                    Environment.Exit(bad + bad2);
                }
                if (args.Length > 0 && args[0] == "--testfmt")
                {
                    StringBuilder t2 = new StringBuilder();
                    f.SetTs(true);

                    t2.AppendLine("=== 逐行模式（默认）：三次独立读取，间隔 40ms ===");
                    f.SetTsPerLine(true);
                    f.ResetRx();
                    f.FeedTest("low power\r\n", 0);
                    f.FeedTest("MOTOR: 4 =============电机停止=============\r\n", 40);
                    f.FeedTest("回中完成！\r\n", 40);
                    t2.Append(f.DumpRx());
                    t2.AppendLine();

                    t2.AppendLine("=== 逐行模式：一整段一次到达（多行同一时刻）===");
                    f.ResetRx();
                    f.FeedTest("A 行\r\nB 行\r\nC 行\r\n", 0);
                    t2.Append(f.DumpRx());
                    t2.AppendLine();

                    t2.AppendLine("=== 逐行模式：末行没有换行符，120ms 后自动补出 ===");
                    f.ResetRx();
                    f.FeedTest("Waiting for PHY", 0);
                    t2.AppendLine("(刚喂进去时输出长度=" + f.DumpRx().Length + ")");
                    f.FlushTest();
                    t2.Append(f.DumpRx());
                    t2.AppendLine();

                    t2.AppendLine("=== 按包模式（关掉逐行）===");
                    f.SetTsPerLine(false);
                    f.ResetRx();
                    f.FeedTest("low power\r\nStart PHY autonegotiation\r\n", 0);
                    t2.Append(f.DumpRx());
                    t2.AppendLine();

                    System.IO.File.WriteAllText(
                        System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.ExecutablePath), "fmt_test.txt"),
                        t2.ToString(), new UTF8Encoding(false));
                    f.Close();
                    Environment.Exit(0);
                }

                if (args.Length > 0 && args[0] == "--selftest")
                {
                    f.Opacity = 0.01;
                    System.Windows.Forms.Timer t = new System.Windows.Forms.Timer();
                    t.Interval = 1200;
                    t.Tick += delegate { t.Stop(); f.Close(); };
                    f.Shown += delegate { t.Start(); };
                }
                Application.Run(f);
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.ToString(), "程序异常");
            }
        }
    }
}
