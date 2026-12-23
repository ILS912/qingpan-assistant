using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace QingPan
{
    public sealed class MainForm : Form
    {
        private readonly ScanEnvironment _env;
        private readonly string[] _launchArgs;
        private readonly bool _isAdmin;
        private readonly string _version;

        private Panel _header;
        private PictureBox _logo;
        private Label _appTitle;
        private Label _appSubtitle;
        private ModernButton _helpButton;
        private ModernButton _adminButton;

        private Panel _body;
        private StatCard _cardCount;
        private StatCard _cardSize;
        private StatCard _cardSelected;
        private DriveUsageCard _cardDrives;
        private Panel _toolbar;
        private Label _sectionTitle;
        private Label _countLabel;
        private SearchBox _searchBox;
        private ModernButton _rescanButton;
        private FilterSidebar _sidebar;
        private Panel _listHost;
        private CardPanel _listCard;
        private BufferedGrid _grid;
        private GridFooter _gridFooter;
        private StateView _stateView;
        private ActionBar _actionBar;
        private ToolTip _toolTip;

        private List<SuggestionItem> _items = new List<SuggestionItem>();
        private List<SuggestionItem> _displayed = new List<SuggestionItem>();
        private ScanOutcome _lastOutcome;
        private RiskFilter _filter = RiskFilter.All;
        private bool _scanBusy;
        private bool _deleteBusy;
        private bool _hasScanned;
        private int _scanVersion;
        private CancellationTokenSource _opCts;
        private bool _suppressFilterChange;
        private bool _inLayout;
        private bool _uiReady;
        private bool _startupScanStarted;
        private int _lastPercent = 1;
        private string _selectedDriveRoot;
        private string _selectedDriveDisplay = "所选磁盘";
        private string _lastScannedDriveRoot;

        public MainForm(ScanEnvironment environment, string[] args)
        {
            if (environment == null) throw new ArgumentNullException("environment");
            _env = environment;
            _launchArgs = args ?? new string[0];
            _isAdmin = IsAdministrator();
            _version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);

            InitializeForm();
            BuildHeader();
            BuildBody();
            WireEvents();
        }

        private static bool IsAdministrator()
        {
            try
            {
                using (WindowsIdentity identity = WindowsIdentity.GetCurrent())
                {
                    WindowsPrincipal principal = new WindowsPrincipal(identity);
                    return principal.IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch
            {
                return false;
            }
        }

        private void InitializeForm()
        {
            AutoScaleMode = AutoScaleMode.None;
            Text = "清盘助手 · 磁盘清理建议";
            BackColor = Theme.Bg;
            ForeColor = Theme.Text;
            Font = Theme.UiFont(9f, FontStyle.Regular);
            StartPosition = FormStartPosition.CenterScreen;
            KeyPreview = true;
            DoubleBuffered = true;
            try
            {
                Icon icon = LoadAppIcon();
                if (icon != null) Icon = icon;
            }
            catch
            {
                // The icon is cosmetic; never fail to start because of it.
            }
        }

        private static Icon LoadAppIcon()
        {
            using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("QingPan.app.ico"))
            {
                if (stream == null) return null;
                return new Icon(stream);
            }
        }

        private static Bitmap LoadLogoBitmap()
        {
            try
            {
                using (Stream stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("QingPan.app.ico"))
                {
                    if (stream == null) return null;
                    using (Icon icon = new Icon(stream, new Size(256, 256)))
                    {
                        return icon.ToBitmap();
                    }
                }
            }
            catch
            {
                return null;
            }
        }

        private void BuildHeader()
        {
            _header = new Panel();
            _header.BackColor = Theme.Surface;
            _header.Paint += delegate(object sender, PaintEventArgs e)
            {
                using (Pen pen = new Pen(Theme.Border, 1f))
                {
                    e.Graphics.DrawLine(pen, 0, _header.Height - 1, _header.Width, _header.Height - 1);
                }
            };
            Controls.Add(_header);

            _logo = new PictureBox();
            _logo.BackColor = Theme.Surface;
            _logo.SizeMode = PictureBoxSizeMode.Zoom;
            _logo.TabStop = false;
            _logo.Image = LoadLogoBitmap();
            _header.Controls.Add(_logo);

            _appTitle = new Label();
            _appTitle.Text = "清盘助手";
            _appTitle.Font = Theme.UiFont(15.5f, FontStyle.Bold);
            _appTitle.ForeColor = Theme.Text;
            _appTitle.BackColor = Theme.Surface;
            _appTitle.AutoSize = false;
            _appTitle.AutoEllipsis = true;
            _appTitle.TextAlign = ContentAlignment.MiddleLeft;
            _appTitle.UseMnemonic = false;
            _header.Controls.Add(_appTitle);

            _appSubtitle = new Label();
            _appSubtitle.Text = "选择要扫描的磁盘 · 先审阅，再勾选，后删除";
            _appSubtitle.Font = Theme.UiFont(8.6f, FontStyle.Regular);
            _appSubtitle.ForeColor = Theme.TextSecondary;
            _appSubtitle.BackColor = Theme.Surface;
            _appSubtitle.AutoSize = false;
            _appSubtitle.AutoEllipsis = true;
            _appSubtitle.TextAlign = ContentAlignment.MiddleLeft;
            _appSubtitle.UseMnemonic = false;
            _header.Controls.Add(_appSubtitle);

            _helpButton = new ModernButton();
            _helpButton.Kind = ButtonKind.Ghost;
            _helpButton.Glyph = Glyph.Info;
            _helpButton.Text = "使用说明";
            _helpButton.CanvasColor = Theme.Surface;
            _header.Controls.Add(_helpButton);

            _adminButton = new ModernButton();
            _adminButton.CanvasColor = Theme.Surface;
            if (_isAdmin)
            {
                _adminButton.Kind = ButtonKind.Status;
                _adminButton.Glyph = Glyph.Check;
                _adminButton.Text = "管理员模式";
                _adminButton.Enabled = false;
                _adminButton.TabStop = false;
            }
            else
            {
                _adminButton.Kind = ButtonKind.Secondary;
                _adminButton.Glyph = Glyph.Shield;
                _adminButton.Text = "以管理员身份重启";
            }
            _header.Controls.Add(_adminButton);
        }

        private DataGridViewColumn MakeColumn(string type, string name, string header, bool fill, int widthOrWeight)
        {
            DataGridViewColumn column = null;
            if (type == "check")
            {
                DataGridViewCheckBoxColumn check = new DataGridViewCheckBoxColumn();
                check.ThreeState = false;
                column = check;
            }
            else
            {
                column = new DataGridViewTextBoxColumn();
            }
            column.Name = name;
            column.HeaderText = header;
            column.ReadOnly = true;
            column.SortMode = DataGridViewColumnSortMode.NotSortable;
            column.Resizable = DataGridViewTriState.False;
            if (fill)
            {
                column.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                column.FillWeight = widthOrWeight;
            }
            else
            {
                column.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
                column.Width = Theme.P(this, widthOrWeight);
            }
            return column;
        }

        private BufferedGrid BuildGrid()
        {
            BufferedGrid grid = new BufferedGrid();
            grid.BackgroundColor = Theme.Surface;
            grid.BorderStyle = BorderStyle.None;
            grid.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            grid.GridColor = Theme.GridLine;
            grid.RowHeadersVisible = false;
            grid.AllowUserToAddRows = false;
            grid.AllowUserToDeleteRows = false;
            grid.AllowUserToResizeRows = false;
            grid.AllowUserToResizeColumns = false;
            grid.AllowUserToOrderColumns = false;
            grid.ReadOnly = true;
            grid.MultiSelect = false;
            grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            grid.AutoGenerateColumns = false;
            grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.None;
            grid.EnableHeadersVisualStyles = false;
            grid.ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.None;
            grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing;
            grid.ColumnHeadersHeight = Theme.P(this, 40f);
            grid.RowTemplate.Height = Theme.P(this, 50f);
            grid.ScrollBars = ScrollBars.Vertical;
            grid.ShowCellToolTips = true;
            grid.ShowRowErrors = false;
            grid.StandardTab = true;
            grid.TabStop = true;
            grid.AccessibleName = "清理建议列表";
            grid.AccessibleDescription = "按风险从低到高排列。空格键切换勾选，回车键定位文件。";
            grid.BackgroundColor = Theme.Surface;
            grid.ColumnHeadersDefaultCellStyle = new DataGridViewCellStyle();
            grid.ColumnHeadersDefaultCellStyle.BackColor = Theme.SurfaceAlt;
            grid.ColumnHeadersDefaultCellStyle.ForeColor = Theme.TextSecondary;
            grid.ColumnHeadersDefaultCellStyle.SelectionBackColor = Theme.SurfaceAlt;
            grid.ColumnHeadersDefaultCellStyle.SelectionForeColor = Theme.TextSecondary;
            grid.ColumnHeadersDefaultCellStyle.Font = Theme.UiFont(8.4f, FontStyle.Bold);
            grid.ColumnHeadersDefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
            grid.ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.False;
            grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(Theme.P(this, 8f), 0, 0, 0);
            grid.DefaultCellStyle = new DataGridViewCellStyle();
            grid.DefaultCellStyle.BackColor = Theme.Surface;
            grid.DefaultCellStyle.ForeColor = Theme.Text;
            grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(244, 249, 255);
            grid.DefaultCellStyle.SelectionForeColor = Theme.Text;
            grid.DefaultCellStyle.Font = Theme.UiFont(8.75f, FontStyle.Regular);
            grid.DefaultCellStyle.WrapMode = DataGridViewTriState.False;
            grid.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleLeft;
            grid.DefaultCellStyle.Padding = new Padding(Theme.P(this, 8f), 0, Theme.P(this, 4f), 0);
            grid.RowHeadersWidth = 4;
            grid.RowHeadersWidthSizeMode = DataGridViewRowHeadersWidthSizeMode.DisableResizing;

            DataGridViewCheckBoxColumn check = (DataGridViewCheckBoxColumn)MakeColumn("check", "colCheck", "选择", false, 54);
            check.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            check.DefaultCellStyle.Padding = Padding.Empty;
            check.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            check.HeaderCell.Style.Padding = Padding.Empty;
            grid.Columns.Add(check);

            DataGridViewTextBoxColumn risk = (DataGridViewTextBoxColumn)MakeColumn("text", "colRisk", "风险", false, 78);
            risk.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            risk.DefaultCellStyle.Padding = Padding.Empty;
            risk.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            risk.HeaderCell.Style.Padding = Padding.Empty;
            grid.Columns.Add(risk);

            DataGridViewTextBoxColumn name = (DataGridViewTextBoxColumn)MakeColumn("text", "colName", "清理对象", true, 29);
            name.MinimumWidth = Theme.P(this, 140f);
            name.DefaultCellStyle.Font = Theme.UiFont(8.85f, FontStyle.Bold);
            grid.Columns.Add(name);

            DataGridViewTextBoxColumn category = (DataGridViewTextBoxColumn)MakeColumn("text", "colCategory", "建议依据", true, 18);
            category.MinimumWidth = Theme.P(this, 105f);
            grid.Columns.Add(category);

            DataGridViewTextBoxColumn location = (DataGridViewTextBoxColumn)MakeColumn("text", "colLocation", "所在位置", true, 38);
            location.MinimumWidth = Theme.P(this, 175f);
            grid.Columns.Add(location);

            DataGridViewTextBoxColumn size = (DataGridViewTextBoxColumn)MakeColumn("text", "colSize", "大小", false, 94);
            size.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            size.DefaultCellStyle.Padding = new Padding(0, 0, Theme.P(this, 12f), 0);
            size.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
            size.HeaderCell.Style.Padding = new Padding(0, 0, Theme.P(this, 12f), 0);
            grid.Columns.Add(size);

            DataGridViewTextBoxColumn modified = (DataGridViewTextBoxColumn)MakeColumn("text", "colDate", "修改日期", false, 114);
            modified.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            modified.DefaultCellStyle.Padding = new Padding(Theme.P(this, 4f), 0, Theme.P(this, 4f), 0);
            modified.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
            modified.HeaderCell.Style.Padding = new Padding(Theme.P(this, 4f), 0, Theme.P(this, 4f), 0);
            grid.Columns.Add(modified);
            grid.RowsDefaultCellStyle.SelectionBackColor = Color.FromArgb(244, 249, 255);
            grid.RowsDefaultCellStyle.SelectionForeColor = Theme.Text;
            grid.RowTemplate.DefaultCellStyle.SelectionBackColor = Color.FromArgb(244, 249, 255);
            grid.RowTemplate.DefaultCellStyle.SelectionForeColor = Theme.Text;
            foreach (DataGridViewColumn column in grid.Columns)
            {
                column.DefaultCellStyle.SelectionBackColor = Color.FromArgb(244, 249, 255);
                column.DefaultCellStyle.SelectionForeColor = Theme.Text;
            }
            return grid;
        }

        private void BuildBody()
        {
            _body = new Panel();
            _body.BackColor = Theme.Bg;
            Controls.Add(_body);

            _cardCount = new StatCard();
            _cardCount.Title = "发现建议";
            _cardCount.Value = "0 项";
            _cardCount.SetRiskCounts(0, 0, 0);
            _body.Controls.Add(_cardCount);

            _cardSize = new StatCard();
            _cardSize.Title = "可审阅大小";
            _cardSize.Value = "0 B";
            _cardSize.Subtitle = "按当前建议统计，不是必须删除";
            _body.Controls.Add(_cardSize);

            _cardSelected = new StatCard();
            _cardSelected.Title = "已勾选";
            _cardSelected.Value = "0 项";
            _cardSelected.Subtitle = "0 B · 不会自动勾选";
            _body.Controls.Add(_cardSelected);

            _cardDrives = new DriveUsageCard();
            _body.Controls.Add(_cardDrives);

            _toolbar = new Panel();
            _toolbar.BackColor = Theme.Bg;
            _body.Controls.Add(_toolbar);

            _sectionTitle = new Label();
            _sectionTitle.Text = "清理建议";
            _sectionTitle.Font = Theme.UiFont(13.2f, FontStyle.Bold);
            _sectionTitle.ForeColor = Theme.Text;
            _sectionTitle.BackColor = Theme.Bg;
            _sectionTitle.AutoSize = false;
            _sectionTitle.AutoEllipsis = true;
            _sectionTitle.TextAlign = ContentAlignment.MiddleLeft;
            _sectionTitle.UseMnemonic = false;
            _toolbar.Controls.Add(_sectionTitle);

            _countLabel = new Label();
            _countLabel.Text = "尚未扫描";
            _countLabel.Font = Theme.UiFont(8.55f, FontStyle.Regular);
            _countLabel.ForeColor = Theme.TextSecondary;
            _countLabel.BackColor = Theme.Bg;
            _countLabel.AutoSize = false;
            _countLabel.AutoEllipsis = true;
            _countLabel.TextAlign = ContentAlignment.MiddleLeft;
            _countLabel.UseMnemonic = false;
            _toolbar.Controls.Add(_countLabel);

            _searchBox = new SearchBox();
            _toolbar.Controls.Add(_searchBox);

            _rescanButton = new ModernButton();
            _rescanButton.Kind = ButtonKind.Secondary;
            _rescanButton.Glyph = Glyph.Refresh;
            _rescanButton.Text = "重新扫描";
            _rescanButton.CanvasColor = Theme.Bg;
            _toolbar.Controls.Add(_rescanButton);

            _sidebar = new FilterSidebar();
            _body.Controls.Add(_sidebar);

            _listHost = new Panel();
            _listHost.BackColor = Theme.Bg;
            _body.Controls.Add(_listHost);

            _listCard = new CardPanel();
            _listCard.CanvasColor = Theme.Bg;
            _listCard.FillColor = Theme.Surface;
            _listCard.BackColor = Theme.Surface;
            _listCard.BorderColor = Theme.Border;
            _listCard.Radius = 14;
            _listHost.Controls.Add(_listCard);

            _grid = BuildGrid();
            _listCard.Controls.Add(_grid);

            _gridFooter = new GridFooter();
            _listCard.Controls.Add(_gridFooter);

            _stateView = new StateView();
            _stateView.Visible = false;
            _listHost.Controls.Add(_stateView);

            _actionBar = new ActionBar();
            _body.Controls.Add(_actionBar);

            _toolTip = new ToolTip();
            _toolTip.AutoPopDelay = 8000;
            _toolTip.InitialDelay = 350;
            _toolTip.ReshowDelay = 120;
            _toolTip.ShowAlways = true;
            _toolTip.SetToolTip(_rescanButton, "重新选择扫描磁盘并扫描（若已勾选对象，会先询问是否清空当前勾选）");
            _toolTip.SetToolTip(_helpButton, "查看扫描范围、风险分级和删除规则");
            if (!_isAdmin) _toolTip.SetToolTip(_adminButton, "以管理员身份重新启动，可扫描更多 Windows 系统位置");
            _toolTip.SetToolTip(_searchBox, "搜索文件名、路径、类别或清理依据（Ctrl+F）");
            _toolTip.SetToolTip(_sidebar, "按风险分类筛选（不会改变列表中的风险排序）");
            _toolTip.SetToolTip(_actionBar.ClearButton, "取消勾选当前所有对象");
            _toolTip.SetToolTip(_actionBar.RecycleButton, "安全选项：移到回收站，可从回收站还原");
            _toolTip.SetToolTip(_actionBar.PermanentButton, "危险选项：永久删除，不经过回收站，操作前需二次确认");
        }

        private void WireEvents()
        {
            _helpButton.Click += delegate
            {
                if (_deleteBusy) return;
                using (HelpDialog dialog = new HelpDialog(_env, _version))
                {
                    dialog.ShowDialog(this);
                }
            };
            _adminButton.Click += delegate { RelaunchAsAdmin(); };
            _rescanButton.Click += delegate { PromptForDriveAndScan(true, false); };
            _searchBox.QueryChanged += delegate
            {
                if (_suppressFilterChange || _scanBusy || _deleteBusy) return;
                ApplyFilter(true);
            };
            _sidebar.FilterChanged += delegate
            {
                if (_scanBusy || _deleteBusy) return;
                _filter = _sidebar.SelectedFilter;
                ApplyFilter(true);
            };
            _stateView.CancelRequested += delegate
            {
                if (!_scanBusy || _opCts == null) return;
                try { _opCts.Cancel(); } catch { }
                _stateView.ShowScanning("正在取消扫描…", "不会再读取新的文件，请稍候。", _lastPercent);
            };
            _stateView.RetryRequested += delegate { PromptForDriveAndScan(true, false); };
            _actionBar.SelectLowButton.Click += delegate { SelectAllLowRisk(); };
            _actionBar.ClearButton.Click += delegate { ClearSelection(); };
            _actionBar.RecycleButton.Click += async delegate { await ConfirmAndDeleteAsync(DeleteMode.Recycle); };
            _actionBar.PermanentButton.Click += async delegate { await ConfirmAndDeleteAsync(DeleteMode.Permanent); };
            _grid.CellPainting += GridCellPainting;
            _grid.CellMouseDown += GridCellMouseDown;
            _grid.CellDoubleClick += GridCellDoubleClick;
            _grid.KeyDown += GridKeyDown;
            _listCard.Resize += delegate { LayoutListCard(); };
            _listHost.Resize += delegate { LayoutListHost(); };
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            _uiReady = true;
            ApplyInitialWindowSize();
            ApplyGridMetrics();
            UpdateOverallCards();
            UpdateSelectionSummary();
            UpdateCountLabel();
            UpdateFooter();
            _listCard.Visible = false;
            _stateView.Visible = true;
            _stateView.ShowPrompt("选择磁盘后开始扫描",
                "清盘助手只扫描你选择的磁盘；扫描过程只读，不会自动删除任何文件。");
            UpdateInteractionState();
            LayoutAll();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (!_startupScanStarted)
            {
                _startupScanStarted = true;
                PromptForDriveAndScan(false, true);
            }
        }

        private void ApplyInitialWindowSize()
        {
            Rectangle area = Screen.FromControl(this).WorkingArea;
            int minW = Math.Min(Theme.P(this, 1040f), Math.Max(Theme.P(this, 760f), area.Width - Theme.P(this, 24f)));
            int minH = Math.Min(Theme.P(this, 720f), Math.Max(Theme.P(this, 580f), area.Height - Theme.P(this, 36f)));
            MinimumSize = new Size(minW, minH);
            int desiredW = Theme.P(this, 1260f);
            int desiredH = Theme.P(this, 840f);
            int w = Math.Min(desiredW, area.Width - Theme.P(this, 30f));
            int h = Math.Min(desiredH, area.Height - Theme.P(this, 54f));
            if (w < minW) w = minW;
            if (h < minH) h = minH;
            ClientSize = new Size(Math.Max(Theme.P(this, 900f), w), Math.Max(Theme.P(this, 600f), h));
            CenterToScreen();
        }

        private void ApplyGridMetrics()
        {
            int headerH = Theme.P(this, 40f);
            int rowH = Theme.P(this, 50f);
            _grid.ColumnHeadersHeight = headerH;
            _grid.RowTemplate.Height = rowH;
            foreach (DataGridViewRow row in _grid.Rows) row.Height = rowH;

            SetColumnWidth("colCheck", 54f);
            SetColumnWidth("colRisk", 78f);
            SetColumnWidth("colSize", 94f);
            SetColumnWidth("colDate", 114f);
            SetColumnMinimumWidth("colName", 140f);
            SetColumnMinimumWidth("colCategory", 105f);
            SetColumnMinimumWidth("colLocation", 175f);
            _grid.Columns["colName"].DefaultCellStyle.Font = Theme.UiFont(8.85f, FontStyle.Bold);
            _grid.ColumnHeadersDefaultCellStyle.Padding = new Padding(Theme.P(this, 8f), 0, 0, 0);
        }

        private void SetColumnWidth(string name, float logical)
        {
            DataGridViewColumn column = _grid.Columns[name];
            if (column != null) column.Width = Theme.P(this, logical);
        }

        private void SetColumnMinimumWidth(string name, float logical)
        {
            DataGridViewColumn column = _grid.Columns[name];
            if (column != null) column.MinimumWidth = Theme.P(this, logical);
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (_uiReady) LayoutAll();
        }

        protected override void OnLayout(LayoutEventArgs levent)
        {
            base.OnLayout(levent);
            if (_uiReady) LayoutAll();
        }

        private void LayoutAll()
        {
            if (!_uiReady || _inLayout || _header == null || _body == null) return;
            _inLayout = true;
            try
            {
                SuspendLayout();
                int w = ClientSize.Width;
                int h = ClientSize.Height;
                int headerH = Theme.P(this, 64f);
                _header.SetBounds(0, 0, w, headerH);
                LayoutHeader();
                _body.SetBounds(0, headerH, w, Math.Max(10, h - headerH));
                LayoutBody();
            }
            finally
            {
                ResumeLayout(false);
                _inLayout = false;
            }
        }

        private void LayoutHeader()
        {
            int w = _header.Width;
            int h = _header.Height;
            int logo = Theme.P(this, 38f);
            _logo.SetBounds(Theme.P(this, 24f), (h - logo) / 2, logo, logo);
            int titleX = Theme.P(this, 74f);
            int buttonH = Theme.P(this, 36f);
            int buttonY = (h - buttonH) / 2;
            int helpW = Theme.P(this, 106f);
            int adminW = _isAdmin ? Theme.P(this, 116f) : Theme.P(this, 190f);
            int adminX = w - Theme.P(this, 24f) - adminW;
            _adminButton.SetBounds(adminX, buttonY, adminW, buttonH);
            int helpX = adminX - Theme.P(this, 8f) - helpW;
            _helpButton.SetBounds(helpX, buttonY, helpW, buttonH);
            int titleW = Math.Max(Theme.P(this, 80f), helpX - Theme.P(this, 12f) - titleX);
            _appTitle.SetBounds(titleX, Theme.P(this, 8f), titleW, Theme.P(this, 28f));
            _appSubtitle.SetBounds(titleX, Theme.P(this, 34f), titleW, Theme.P(this, 20f));
        }

        private void LayoutBody()
        {
            int bw = _body.Width;
            int bh = _body.Height;
            int L = Theme.P(this, 24f);
            int R = Theme.P(this, 24f);
            int top = Theme.P(this, 17f);
            int bottom = Theme.P(this, 14f);
            int contentW = Math.Max(Theme.P(this, 200f), bw - L - R);
            int gap = Theme.P(this, 14f);
            int cardW = (contentW - gap * 3) / 4;
            int extra = contentW - gap * 3 - cardW * 4;
            int cardH = Theme.P(this, 104f);
            int x = L;
            _cardCount.SetBounds(x, top, cardW, cardH);
            x += cardW + gap;
            _cardSize.SetBounds(x, top, cardW, cardH);
            x += cardW + gap;
            _cardSelected.SetBounds(x, top, cardW, cardH);
            x += cardW + gap;
            _cardDrives.SetBounds(x, top, cardW + extra, cardH);

            int y = top + cardH + Theme.P(this, 13f);
            int toolbarH = Theme.P(this, 40f);
            _toolbar.SetBounds(L, y, contentW, toolbarH);
            LayoutToolbar();
            y += toolbarH + Theme.P(this, 10f);

            int bottomH = Theme.P(this, 72f);
            int bottomY = bh - bottom - bottomH;
            _actionBar.SetBounds(L, bottomY, contentW, bottomH);

            int listTop = y;
            int listH = Math.Max(Theme.P(this, 120f), bottomY - Theme.P(this, 12f) - listTop);
            int sideW = Theme.P(this, 192f);
            _sidebar.SetBounds(L, listTop, sideW, listH);
            _listHost.SetBounds(L + sideW + gap, listTop, Math.Max(Theme.P(this, 200f), contentW - sideW - gap), listH);
            LayoutListHost();
        }

        private void LayoutToolbar()
        {
            int w = _toolbar.Width;
            int h = _toolbar.Height;
            Size titleSize = TextRenderer.MeasureText("清理建议", _sectionTitle.Font, new Size(2000, 200),
                TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
            int titleW = titleSize.Width + Theme.P(this, 2f);
            _sectionTitle.SetBounds(0, 0, titleW, h);
            int countX = titleW + Theme.P(this, 12f);
            int buttonH = Theme.P(this, 38f);
            int buttonY = (h - buttonH) / 2;
            int rescanW = Theme.P(this, 132f);
            _rescanButton.SetBounds(w - rescanW, buttonY, rescanW, buttonH);
            int availableForSearch = w - rescanW - Theme.P(this, 10f) - countX - Theme.P(this, 165f);
            int searchW = Math.Min(Theme.P(this, 274f), Math.Max(Theme.P(this, 140f), availableForSearch));
            int searchX = _rescanButton.Left - Theme.P(this, 10f) - searchW;
            _searchBox.SetBounds(searchX, buttonY, searchW, buttonH);
            int countW = Math.Max(0, searchX - Theme.P(this, 8f) - countX);
            _countLabel.SetBounds(countX, 0, countW, h);
        }

        private void LayoutListHost()
        {
            if (_listHost == null) return;
            Rectangle r = _listHost.ClientRectangle;
            if (_listCard != null) _listCard.Bounds = r;
            if (_stateView != null) _stateView.Bounds = r;
            LayoutListCard();
        }

        private void LayoutListCard()
        {
            if (_listCard == null || _grid == null || _gridFooter == null) return;
            int w = _listCard.Width;
            int h = _listCard.Height;
            int footerH = Theme.P(this, 35f);
            _grid.SetBounds(0, 0, Math.Max(0, w), Math.Max(0, h - footerH));
            _gridFooter.SetBounds(0, Math.Max(0, h - footerH), Math.Max(0, w), footerH);
        }

        // ------------------------------------------------------------------
        // Dashboard / list state
        // ------------------------------------------------------------------

        private void UpdateOverallCards()
        {
            int low = 0, medium = 0, high = 0;
            long bytes = 0;
            foreach (SuggestionItem item in _items)
            {
                bytes += item.Size;
                if (item.Risk == RiskLevel.Low) low++;
                else if (item.Risk == RiskLevel.Medium) medium++;
                else high++;
            }
            _cardCount.Value = _items.Count + " 项";
            _cardCount.SetRiskCounts(low, medium, high);
            _cardSize.Value = Fmt.Bytes(bytes);
            _cardSize.Subtitle = bytes > 0 ? "按当前建议统计，不是必须删除" : "当前没有可审阅的清理建议";
            _sidebar.SetCounts(_items.Count, low, medium, high);
        }

        private int CountSelected(out int low, out int medium, out int high, out long bytes)
        {
            int count = 0;
            low = medium = high = 0;
            bytes = 0;
            foreach (SuggestionItem item in _items)
            {
                if (!item.Selected) continue;
                count++;
                bytes += item.Size;
                if (item.Risk == RiskLevel.Low) low++;
                else if (item.Risk == RiskLevel.Medium) medium++;
                else high++;
            }
            return count;
        }

        private int CountSelected()
        {
            int low, medium, high;
            long bytes;
            return CountSelected(out low, out medium, out high, out bytes);
        }

        private List<SuggestionItem> GetSelectedItems()
        {
            List<SuggestionItem> selected = new List<SuggestionItem>();
            foreach (SuggestionItem item in _items)
            {
                if (item.Selected) selected.Add(item);
            }
            return selected;
        }

        private void UpdateSelectionSummary()
        {
            if (_actionBar == null) return;
            int low, medium, high;
            long bytes;
            int selected = CountSelected(out low, out medium, out high, out bytes);
            _cardSelected.Value = selected.ToString() + " 项";
            _cardSelected.Subtitle = Fmt.Bytes(bytes) + (selected == 0 ? " · 不会自动勾选" : " · 已选择，尚未处理");
            _cardSelected.Emphasized = selected > 0;
            _actionBar.SetSummary(selected, low, medium, high, bytes);

            bool busy = _scanBusy || _deleteBusy;
            int totalLow = 0, selectedLow = 0;
            foreach (SuggestionItem item in _items)
            {
                if (item.Risk == RiskLevel.Low)
                {
                    totalLow++;
                    if (item.Selected) selectedLow++;
                }
            }
            _actionBar.SelectLowButton.Enabled = !busy && totalLow > 0 && selectedLow < totalLow;
            _actionBar.ClearButton.Enabled = !busy && selected > 0;
            _actionBar.RecycleButton.Enabled = !busy && selected > 0;
            _actionBar.PermanentButton.Enabled = !busy && selected > 0;
            _toolTip.SetToolTip(_actionBar.SelectLowButton, totalLow > 0
                ? "勾选全部低风险对象（共 " + totalLow + " 项），之后仍可逐项取消。"
                : "当前没有低风险对象。");
        }

        private void UpdateInteractionState()
        {
            if (_searchBox == null) return;
            bool busy = _scanBusy || _deleteBusy;
            _searchBox.Enabled = !busy && _hasScanned;
            _grid.Enabled = !busy;
            _sidebar.Enabled = !busy && _hasScanned;
            _rescanButton.Enabled = !busy;
            _helpButton.Enabled = !busy;
            if (!_isAdmin) _adminButton.Enabled = !busy;
            UpdateSelectionSummary();
        }

        private void UpdateCountLabel()
        {
            if (_countLabel == null) return;
            if (!_hasScanned || _lastOutcome == null)
            {
                _countLabel.Text = _scanBusy ? "正在扫描…" : "尚未扫描";
                return;
            }
            if (_items.Count == 0)
            {
                _countLabel.Text = "0 项 · 未发现可建议清理的对象";
            }
            else if (_displayed.Count == _items.Count)
            {
                _countLabel.Text = "共 " + _items.Count + " 项 · 按风险从低到高";
            }
            else
            {
                _countLabel.Text = "显示 " + _displayed.Count + " / " + _items.Count + " 项 · 按风险从低到高";
            }
        }

        private void UpdateFooter()
        {
            if (_gridFooter == null) return;
            if (_lastOutcome == null)
            {
                _gridFooter.SetText("扫描完成后会在这里显示检查统计。", string.Empty, Theme.TextSecondary);
                return;
            }
            if (_items.Count > 0 && _displayed.Count == 0)
            {
                _gridFooter.SetText("没有符合当前筛选的对象，请调整搜索词或切换风险分类。", "悬停查看依据 · 双击条目定位文件", Theme.TextSecondary);
                return;
            }
            string meta = "检查 " + Fmt.Count(_lastOutcome.FilesChecked) + " 个文件 · 跳过 "
                + Fmt.Count(_lastOutcome.AccessDenied) + " 个无权限位置 · 用时 "
                + _lastOutcome.Duration.TotalSeconds.ToString("0.0") + " 秒";
            if (_lastOutcome.DeepScanTruncated) meta += " · 大文件查找达到时间上限";
            _gridFooter.SetText(meta, "悬停查看依据 · 双击条目定位文件",
                _lastOutcome.DeepScanTruncated ? Theme.Medium : Theme.TextSecondary);
        }

        private string BuildEmptyDetail(ScanOutcome outcome)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("本次扫描没有找到符合白名单规则的清理建议。临时文件可能尚新、缓存为空，或相关位置不存在。");
            if (outcome != null && outcome.AccessDenied > 0)
            {
                sb.Append(" 已跳过 ").Append(outcome.AccessDenied).Append(" 个无权限位置。");
            }
            if (!_isAdmin)
            {
                sb.Append(" 当前为标准权限；可点击右上角“以管理员身份重启”后再扫描。");
            }
            if (outcome != null && outcome.DeepScanTruncated)
            {
                sb.Append(" 大文件查找达到了时间上限，结果可能不完整。");
            }
            return sb.ToString();
        }

        // ------------------------------------------------------------------
        // Filtering and grid
        // ------------------------------------------------------------------

        private void ApplyFilter(bool resetScroll)
        {
            if (_grid == null || _searchBox == null || _sidebar == null) return;
            _filter = _sidebar.SelectedFilter;
            string query = _searchBox.Query.Trim();
            string[] tokens = query.Split(new char[] { ' ', '\t', '\u3000' }, StringSplitOptions.RemoveEmptyEntries);
            List<SuggestionItem> shown = new List<SuggestionItem>();
            foreach (SuggestionItem item in _items)
            {
                if (_filter != RiskFilter.All && (int)item.Risk != (int)_filter - 1) continue;
                if (!MatchesTokens(item, tokens)) continue;
                shown.Add(item);
            }
            _displayed = shown;
            RebuildGrid(resetScroll);
            UpdateCountLabel();
            UpdateFooter();
        }

        private static bool MatchesTokens(SuggestionItem item, string[] tokens)
        {
            if (tokens == null || tokens.Length == 0) return true;
            for (int i = 0; i < tokens.Length; i++)
            {
                string token = tokens[i];
                bool found = ContainsIgnoreCase(item.Name, token)
                    || ContainsIgnoreCase(item.Path, token)
                    || ContainsIgnoreCase(item.Category, token)
                    || ContainsIgnoreCase(item.Reason, token)
                    || ContainsIgnoreCase(RiskInfo.Name(item.Risk), token);
                if (!found) return false;
            }
            return true;
        }

        private static bool ContainsIgnoreCase(string text, string token)
        {
            return !string.IsNullOrEmpty(text) && text.IndexOf(token, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private void RebuildGrid(bool resetScroll)
        {
            try
            {
                _grid.SuspendLayout();
                _grid.Rows.Clear();
                foreach (SuggestionItem item in _displayed)
                {
                    object[] values = new object[]
                    {
                        item.Selected,
                        RiskInfo.Name(item.Risk),
                        item.Name,
                        item.Category,
                        item.DirectoryPath,
                        Fmt.Bytes(item.Size),
                        Fmt.Date(item.LastWriteUtc.ToLocalTime())
                    };
                    int index = _grid.Rows.Add(values);
                    DataGridViewRow row = _grid.Rows[index];
                    row.Tag = item;
                    for (int c = 0; c < row.Cells.Count; c++)
                    {
                        row.Cells[c].ToolTipText = item.TooltipText;
                    }
                }
                _grid.ClearSelection();
                _grid.CurrentCell = null;
                if (resetScroll && _grid.Rows.Count > 0)
                {
                    try { _grid.FirstDisplayedScrollingRowIndex = 0; } catch { }
                }
            }
            finally
            {
                _grid.ResumeLayout();
            }
        }

        private void RefreshGridCheckboxValues()
        {
            try
            {
                foreach (DataGridViewRow row in _grid.Rows)
                {
                    SuggestionItem item = row.Tag as SuggestionItem;
                    if (item == null) continue;
                    row.Cells[0].Value = item.Selected;
                }
            }
            finally
            {
            }
            _grid.Invalidate();
        }

        private void ToggleRow(int rowIndex)
        {
            if (rowIndex < 0 || rowIndex >= _grid.Rows.Count) return;
            SuggestionItem item = _grid.Rows[rowIndex].Tag as SuggestionItem;
            if (item == null) return;
            item.Selected = !item.Selected;
            _grid.Rows[rowIndex].Cells[0].Value = item.Selected;
            _grid.InvalidateRow(rowIndex);
            UpdateSelectionSummary();
        }

        private void SelectAllLowRisk()
        {
            if (_scanBusy || _deleteBusy) return;
            bool changed = false;
            foreach (SuggestionItem item in _items)
            {
                if (item.Risk == RiskLevel.Low && !item.Selected)
                {
                    item.Selected = true;
                    changed = true;
                }
            }
            if (changed)
            {
                RefreshGridCheckboxValues();
                UpdateSelectionSummary();
            }
        }

        private void ClearSelection()
        {
            if (_scanBusy || _deleteBusy) return;
            bool changed = false;
            foreach (SuggestionItem item in _items)
            {
                if (item.Selected)
                {
                    item.Selected = false;
                    changed = true;
                }
            }
            if (changed)
            {
                RefreshGridCheckboxValues();
                UpdateSelectionSummary();
            }
        }

        private void GridCellPainting(object sender, DataGridViewCellPaintingEventArgs e)
        {
            if (e.RowIndex < 0) return;
            if (e.ColumnIndex != 0 && e.ColumnIndex != 1)
            {
                e.Paint(e.ClipBounds, e.PaintParts & ~DataGridViewPaintParts.Focus);
                e.Handled = true;
                return;
            }
            SuggestionItem item = _grid.Rows[e.RowIndex].Tag as SuggestionItem;
            if (item == null) return;

            e.PaintBackground(e.CellBounds, true);
            Graphics g = e.Graphics;
            Theme.Prepare(g);

            if (e.ColumnIndex == 0)
            {
                bool isChecked = false;
                try { isChecked = Convert.ToBoolean(e.Value); } catch { isChecked = item.Selected; }
                int s = Theme.P(this, 18f);
                int x = e.CellBounds.X + (e.CellBounds.Width - s) / 2;
                int y = e.CellBounds.Y + (e.CellBounds.Height - s) / 2;
                RectangleF box = new RectangleF(x + 0.5f, y + 0.5f, s - 1f, s - 1f);
                if (isChecked)
                {
                    Theme.FillAndStrokeRound(g, Theme.Accent, Theme.Accent, box, Theme.Scale(this, 5f), 1f);
                    Theme.DrawGlyph(g, new RectangleF(x, y, s, s), Glyph.Check, Color.White);
                }
                else
                {
                    Theme.FillAndStrokeRound(g, Color.White, Theme.BorderStrong, box, Theme.Scale(this, 5f), Theme.Scale(this, 1.25f));
                }
            }
            else
            {
                Color color = Theme.RiskColor(item.Risk);
                Color soft = Theme.RiskSoftColor(item.Risk);
                Color border = Theme.RiskBorderColor(item.Risk);
                int pw = Theme.P(this, 48f);
                int ph = Theme.P(this, 24f);
                int x = e.CellBounds.X + (e.CellBounds.Width - pw) / 2;
                int y = e.CellBounds.Y + (e.CellBounds.Height - ph) / 2;
                RectangleF pill = new RectangleF(x + 0.5f, y + 0.5f, pw - 1f, ph - 1f);
                Theme.FillAndStrokeRound(g, soft, border, pill, ph / 2f, 1f);
                Theme.DrawText(g, RiskInfo.Name(item.Risk), Theme.UiFont(8.1f, FontStyle.Bold), color,
                    new Rectangle(x, y, pw, ph),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
            }
            e.Paint(e.ClipBounds, DataGridViewPaintParts.Border);
            e.Handled = true;
        }

        private void GridCellMouseDown(object sender, DataGridViewCellMouseEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex != 0) return;
            if (e.Button != MouseButtons.Left) return;
            if (_scanBusy || _deleteBusy) return;
            ToggleRow(e.RowIndex);
        }

        private void GridCellDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex == 0) return;
            OpenItemLocation(e.RowIndex);
        }

        private void GridKeyDown(object sender, KeyEventArgs e)
        {
            if (_grid.CurrentCell == null || _grid.CurrentCell.RowIndex < 0) return;
            if (e.KeyCode == Keys.Space && !_scanBusy && !_deleteBusy)
            {
                ToggleRow(_grid.CurrentCell.RowIndex);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Enter)
            {
                OpenItemLocation(_grid.CurrentCell.RowIndex);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }

        private void OpenItemLocation(int rowIndex)
        {
            if (rowIndex < 0 || rowIndex >= _grid.Rows.Count) return;
            SuggestionItem item = _grid.Rows[rowIndex].Tag as SuggestionItem;
            if (item == null) return;
            if (!File.Exists(item.Path))
            {
                MessageBox.Show(this, "这个文件已经不在原位置。请重新扫描以刷新建议列表。", "清盘助手",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo("explorer.exe", "/select,\"" + item.Path + "\"");
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法打开所在位置：" + ex.Message, "清盘助手",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // ------------------------------------------------------------------
        // Scanning
        // ------------------------------------------------------------------

        private List<DriveSnapshot> BuildDriveChoices()
        {
            List<DriveSnapshot> choices = new List<DriveSnapshot>();
            if (_env.IsSandbox)
            {
                foreach (string root in _env.DriveRoots)
                {
                    DriveSnapshot snapshot = DriveCatalog.CreateSnapshot(root, true);
                    if (snapshot != null) choices.Add(snapshot);
                }
                return choices;
            }
            return DriveCatalog.GetAvailableDrives();
        }

        private void PromptForDriveAndScan(bool fromUser, bool startup)
        {
            if (_scanBusy || _deleteBusy) return;
            DriveSnapshot chosen = null;
            string preferredRoot = fromUser ? _selectedDriveRoot : null;
            while (chosen == null)
            {
                using (DriveSelectionDialog dialog = new DriveSelectionDialog(BuildDriveChoices(),
                    preferredRoot, fromUser))
                {
                    if (dialog.ShowDialog(this) != DialogResult.OK || dialog.SelectedDrive == null)
                    {
                        // Cancelling the very first chooser exits without scanning anything.
                        if (startup) Close();
                        return;
                    }
                    DriveSnapshot candidate = dialog.SelectedDrive;
                    if (!DriveCatalog.VolumeMatches(candidate.Root, candidate.VolumeIdentity))
                    {
                        MessageBox.Show(this,
                            "所选磁盘在确认前发生了变化，或无法确认它的卷标识。\r\n\r\n请重新选择要扫描的磁盘。",
                            "清盘助手", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                        preferredRoot = null;
                        continue;
                    }
                    chosen = candidate;
                }
            }

            if (fromUser && CountSelected() > 0)
            {
                DialogResult answer = MessageBox.Show(this,
                    "重新扫描会清空当前勾选的项目，但不会删除任何文件。\r\n\r\n继续重新扫描吗？",
                    "清盘助手", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
                if (answer != DialogResult.Yes) return;
            }

            ApplyDriveSelection(chosen);
            StartScan();
        }

        private void ApplyDriveSelection(DriveSnapshot chosen)
        {
            string newRoot;
            try { newRoot = Path.GetFullPath(chosen.Root); }
            catch { newRoot = chosen.Root; }
            if (!string.IsNullOrEmpty(newRoot) && newRoot.Length > 3) newRoot = newRoot.TrimEnd('\\');

            bool changingDisk = _hasScanned && !string.IsNullOrEmpty(_lastScannedDriveRoot)
                && !SameRoot(_lastScannedDriveRoot, newRoot);
            if (changingDisk) ResetResultsForDifferentDrive();

            _selectedDriveRoot = newRoot;
            _selectedDriveDisplay = chosen.DisplayLabel;
            _env.DriveRoots.Clear();
            _env.DriveRoots.Add(newRoot);
            _env.SelectedVolumeIdentity = chosen.VolumeIdentity;
            Text = "清盘助手 · " + _selectedDriveDisplay + " 清理建议";
        }

        private static bool SameRoot(string left, string right)
        {
            if (string.IsNullOrEmpty(left) || string.IsNullOrEmpty(right)) return false;
            try
            {
                string a = Path.GetFullPath(left).TrimEnd('\\');
                string b = Path.GetFullPath(right).TrimEnd('\\');
                return string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
            }
            catch
            {
                return false;
            }
        }

        private void ResetResultsForDifferentDrive()
        {
            _stateView.StopAnimation();
            _items.Clear();
            _displayed.Clear();
            _lastOutcome = null;
            _hasScanned = false;
            _lastScannedDriveRoot = null;
            _filter = RiskFilter.All;
            _sidebar.SelectedFilter = RiskFilter.All;
            _suppressFilterChange = true;
            try { _searchBox.Query = string.Empty; }
            finally { _suppressFilterChange = false; }
            _grid.Rows.Clear();
            _cardDrives.SetDrives(new List<DriveSnapshot>());
            UpdateOverallCards();
            UpdateSelectionSummary();
            UpdateCountLabel();
            UpdateFooter();
        }

        private async void StartScan()
        {
            if (_scanBusy || _deleteBusy) return;
            if (string.IsNullOrEmpty(_selectedDriveRoot) || string.IsNullOrEmpty(_env.SelectedVolumeIdentity)
                || !DriveCatalog.VolumeMatches(_selectedDriveRoot, _env.SelectedVolumeIdentity))
            {
                MessageBox.Show(this, "所选磁盘已发生变化或无法读取，请重新选择要扫描的磁盘。",
                    "清盘助手", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                _stateView.ShowPrompt("请重新选择要扫描的磁盘",
                    "清盘助手只扫描你选择的磁盘；扫描过程只读，不会自动删除任何文件。");
                PromptForDriveAndScan(false, false);
                return;
            }
            int version = ++_scanVersion;
            if (_opCts != null)
            {
                try { _opCts.Dispose(); } catch { }
            }
            _opCts = new CancellationTokenSource();
            CancellationToken token = _opCts.Token;
            _scanBusy = true;
            _lastPercent = 1;
            UpdateInteractionState();
            _listCard.Visible = false;
            _stateView.Visible = true;
            _stateView.BringToFront();
            _stateView.ShowScanning("准备扫描", "正在检查 " + _selectedDriveDisplay + " 上可读取的位置…",
                1, _selectedDriveDisplay);
            UpdateCountLabel();

            IProgress<ScanProgress> progress = new Progress<ScanProgress>(delegate(ScanProgress p)
            {
                if (version != _scanVersion || !_scanBusy) return;
                _lastPercent = p.Percent;
                _stateView.ShowScanning(p.Phase, p.Detail, p.Percent);
            });

            try
            {
                CleanupScanner scanner = new CleanupScanner(_env);
                ScanOutcome outcome = await Task.Run<ScanOutcome>(delegate
                {
                    return scanner.Scan(delegate(ScanProgress p) { progress.Report(p); }, token);
                });

                if (version != _scanVersion) return;
                if (outcome.WasCancelled)
                {
                    RestoreAfterCancelledScan();
                    return;
                }
                if (!string.IsNullOrEmpty(outcome.ErrorMessage))
                {
                    _stateView.StopAnimation();
                    _listCard.Visible = false;
                    _stateView.Visible = true;
                    _stateView.ShowError("扫描时发生错误：" + outcome.ErrorMessage + "\r\n没有修改或删除任何文件。你可以点击“重新扫描”再试一次。");
                    _stateView.BringToFront();
                    return;
                }
                if (!DriveCatalog.VolumeMatches(_selectedDriveRoot, _env.SelectedVolumeIdentity))
                {
                    ResetResultsForDifferentDrive();
                    _listCard.Visible = false;
                    _stateView.Visible = true;
                    _stateView.ShowError("扫描期间所选磁盘发生更换或已无法读取，本次结果已丢弃。\r\n没有修改或删除任何文件。请点击“重新扫描”重新选择磁盘。");
                    _stateView.BringToFront();
                    return;
                }

                _lastOutcome = outcome;
                _items = outcome.Items;
                foreach (SuggestionItem item in _items) item.Selected = false;
                _hasScanned = true;
                _lastScannedDriveRoot = _selectedDriveRoot;
                _filter = RiskFilter.All;
                _sidebar.SelectedFilter = RiskFilter.All;
                _suppressFilterChange = true;
                try { _searchBox.Query = string.Empty; }
                finally { _suppressFilterChange = false; }
                _displayed.Clear();

                _stateView.StopAnimation();
                if (_items.Count > 0)
                {
                    _stateView.Visible = false;
                    _listCard.Visible = true;
                    _listCard.BringToFront();
                    ApplyFilter(false);
                }
                else
                {
                    _listCard.Visible = false;
                    _stateView.Visible = true;
                    _stateView.ShowEmpty(BuildEmptyDetail(outcome));
                    _stateView.BringToFront();
                    _grid.Rows.Clear();
                }
                _cardDrives.SetDrives(outcome.Drives);
                UpdateOverallCards();
                UpdateSelectionSummary();
                UpdateCountLabel();
                UpdateFooter();
            }
            catch (Exception ex)
            {
                if (version == _scanVersion)
                {
                    _stateView.StopAnimation();
                    _listCard.Visible = false;
                    _stateView.Visible = true;
                    _stateView.ShowError("扫描时发生意外错误：" + ex.Message + "\r\n没有修改或删除任何文件。你可以点击“重新扫描”再试一次。");
                    _stateView.BringToFront();
                }
            }
            finally
            {
                if (version == _scanVersion)
                {
                    _scanBusy = false;
                    UpdateInteractionState();
                    UpdateCountLabel();
                }
            }
        }

        private void RestoreAfterCancelledScan()
        {
            _stateView.StopAnimation();
            _listCard.Visible = false;
            _stateView.Visible = true;
            if (_hasScanned && _items.Count > 0)
            {
                _stateView.Visible = false;
                _listCard.Visible = true;
                _listCard.BringToFront();
            }
            else if (_hasScanned && _lastOutcome != null)
            {
                _stateView.ShowEmpty(BuildEmptyDetail(_lastOutcome));
                _stateView.BringToFront();
            }
            else
            {
                _stateView.ShowError("扫描已取消，没有生成清理建议。\r\n没有修改或删除任何文件。点击“重新扫描”可以重新开始。");
                _stateView.BringToFront();
            }
            UpdateCountLabel();
        }

        // ------------------------------------------------------------------
        // Confirmed deletion
        // ------------------------------------------------------------------

        private async Task ConfirmAndDeleteAsync(DeleteMode mode)
        {
            if (_scanBusy || _deleteBusy) return;
            List<SuggestionItem> selected = GetSelectedItems();
            if (selected.Count == 0) return;
            using (ConfirmDeleteDialog dialog = new ConfirmDeleteDialog(selected, mode))
            {
                if (dialog.ShowDialog(this) != DialogResult.OK) return;
            }
            await RunDeleteAsync(selected, mode);
        }

        private async Task RunDeleteAsync(List<SuggestionItem> selected, DeleteMode mode)
        {
            _deleteBusy = true;
            if (_opCts != null)
            {
                try { _opCts.Dispose(); } catch { }
            }
            _opCts = new CancellationTokenSource();
            CancellationToken token = _opCts.Token;
            string title = mode == DeleteMode.Recycle ? "正在移到回收站…" : "正在永久删除…";
            string phase = mode == DeleteMode.Recycle ? "移到回收站" : "永久删除";
            _stateView.StopAnimation();
            _stateView.ShowWorking(title, phase, "正在处理 0 / " + selected.Count + " 项，请稍候…", 0);
            _listCard.Visible = false;
            _stateView.Visible = true;
            _stateView.BringToFront();
            UpdateInteractionState();
            UpdateCountLabel();

            IProgress<DeleteProgress> progress = new Progress<DeleteProgress>(delegate(DeleteProgress p)
            {
                if (!_deleteBusy) return;
                int pct = p.Total > 0 ? (int)(p.Completed * 100.0 / p.Total) : 100;
                string current = string.Empty;
                try { current = Path.GetFileName(p.CurrentPath); } catch { }
                string detail = "已完成 " + p.Completed + " / " + p.Total + " 项";
                if (!string.IsNullOrEmpty(current)) detail += " · 最近：" + current;
                _stateView.ShowWorking(title, phase, detail, pct);
            });

            DeleteOutcome outcome = null;
            Exception failure = null;
            string selectedVolumeIdentity = _env.SelectedVolumeIdentity;
            try
            {
                outcome = await Task.Run<DeleteOutcome>(delegate
                {
                    return DeletionService.Delete(selected, mode, _env.AppDataDir, _env.DriveRoots,
                        selectedVolumeIdentity, delegate(DeleteProgress p) { progress.Report(p); }, token);
                });
            }
            catch (Exception ex)
            {
                failure = ex;
            }

            _deleteBusy = false;
            _stateView.StopAnimation();

            if (failure != null)
            {
                RestoreAfterOperationFailure();
                UpdateInteractionState();
                UpdateCountLabel();
                MessageBox.Show(this, "操作过程中出现意外错误：" + failure.Message + "\r\n\r\n已完成的处理以操作记录为准。",
                    "清盘助手", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            HashSet<string> removedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (DeleteFileResult result in outcome.Results)
            {
                if (result.RemovedFromList) removedPaths.Add(result.Path);
            }
            if (removedPaths.Count > 0)
            {
                for (int i = _items.Count - 1; i >= 0; i--)
                {
                    if (removedPaths.Contains(_items[i].Path)) _items.RemoveAt(i);
                }
            }

            _grid.Enabled = true;
            _displayed.Clear();
            if (_items.Count > 0)
            {
                _stateView.Visible = false;
                _listCard.Visible = true;
                _listCard.BringToFront();
                ApplyFilter(false);
            }
            else
            {
                _listCard.Visible = false;
                _stateView.ShowEmpty("所有已勾选的建议项都已处理。当前没有剩余的建议对象，可重新扫描查看是否有新的可清理内容。");
                _stateView.Visible = true;
                _stateView.BringToFront();
                _grid.Rows.Clear();
            }
            RefreshDrivesAfterDelete();
            UpdateOverallCards();
            UpdateInteractionState();
            UpdateCountLabel();
            UpdateFooter();

            using (ResultDialog dialog = new ResultDialog(outcome, mode))
            {
                dialog.ShowDialog(this);
            }
        }

        private void RestoreAfterOperationFailure()
        {
            _stateView.StopAnimation();
            if (_items.Count > 0)
            {
                _stateView.Visible = false;
                _listCard.Visible = true;
                _listCard.BringToFront();
                ApplyFilter(false);
            }
            else if (_hasScanned && _lastOutcome != null)
            {
                _listCard.Visible = false;
                _stateView.Visible = true;
                _stateView.ShowEmpty(BuildEmptyDetail(_lastOutcome));
                _stateView.BringToFront();
            }
            else
            {
                _listCard.Visible = false;
                _stateView.Visible = true;
                _stateView.ShowError("操作未能完成。没有文件被删除或移动，或已完成部分以操作记录为准。");
                _stateView.BringToFront();
            }
        }

        private void RefreshDrivesAfterDelete()
        {
            if (_lastOutcome == null || _lastOutcome.Drives == null) return;
            foreach (DriveSnapshot drive in _lastOutcome.Drives)
            {
                if (!drive.Exists || string.IsNullOrEmpty(drive.Root)) continue;
                try
                {
                    string root = Path.GetPathRoot(Path.GetFullPath(drive.Root));
                    if (string.IsNullOrEmpty(root)) continue;
                    DriveInfo info = new DriveInfo(root);
                    if (info.IsReady)
                    {
                        drive.TotalBytes = info.TotalSize;
                        drive.FreeBytes = info.AvailableFreeSpace;
                    }
                }
                catch
                {
                    // Capacity is informational.
                }
            }
            _cardDrives.SetDrives(_lastOutcome.Drives);
        }

        // ------------------------------------------------------------------
        // Window actions
        // ------------------------------------------------------------------

        private void RelaunchAsAdmin()
        {
            if (_isAdmin || _scanBusy || _deleteBusy) return;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(Application.ExecutablePath, BuildRelaunchArguments());
                psi.UseShellExecute = true;
                psi.Verb = "runas";
                Process.Start(psi);
                Close();
            }
            catch (Win32Exception ex)
            {
                if (ex.NativeErrorCode != 1223)
                {
                    MessageBox.Show(this, "无法以管理员身份重启：" + ex.Message, "清盘助手",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "无法以管理员身份重启：" + ex.Message, "清盘助手",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        private string BuildRelaunchArguments()
        {
            if (_launchArgs == null || _launchArgs.Length == 0) return string.Empty;
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < _launchArgs.Length; i++)
            {
                if (i > 0) sb.Append(' ');
                string arg = _launchArgs[i] ?? string.Empty;
                if (arg.IndexOf(' ') >= 0 || arg.IndexOf('\t') >= 0 || arg.IndexOf('"') >= 0)
                {
                    sb.Append('"').Append(arg.Replace("\"", "\\\"")).Append('"');
                }
                else
                {
                    sb.Append(arg);
                }
            }
            return sb.ToString();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Control && e.KeyCode == Keys.F)
            {
                if (_searchBox.Enabled) _searchBox.FocusSearch();
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.F5)
            {
                PromptForDriveAndScan(true, false);
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
            else if (e.KeyCode == Keys.Escape && _searchBox != null && _searchBox.ContainsFocus)
            {
                if (_searchBox.Query.Length > 0) _searchBox.Query = string.Empty;
                e.Handled = true;
                e.SuppressKeyPress = true;
            }
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (_deleteBusy)
            {
                e.Cancel = true;
                MessageBox.Show(this, "正在处理选中的文件，请等待操作完成后再关闭窗口。", "清盘助手",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (_scanBusy && _opCts != null)
            {
                try { _opCts.Cancel(); } catch { }
            }
            if (_stateView != null) _stateView.StopAnimation();
            base.OnFormClosing(e);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            if (_opCts != null)
            {
                try { _opCts.Dispose(); } catch { }
            }
            base.OnFormClosed(e);
        }
    }
}
