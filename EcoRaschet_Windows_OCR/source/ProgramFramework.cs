using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Windows.Forms;
using System.Linq;


namespace EcoRaschetDesktop
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm());
        }
    }

    sealed class MainForm : Form
    {
        Color forest = Color.FromArgb(20, 49, 39), green = Color.FromArgb(23, 121, 91), pale = Color.FromArgb(244, 247, 243);
        TextBox project = new TextBox(), customer = new TextBox(), address = new TextBox(), phone = new TextBox();
        NumericUpDown width = Num(5.2m, 100m, 2), height = Num(2.8m, 100m, 2), roll = Num(3.2m, 20m, 2), profile = Num(450m, 1000000m, 0), install = Num(1200m, 1000000m, 0), areaOverride = Num(0m, 10000m, 2);
        ComboBox fabric = new ComboBox();
        CheckBox reserve = new CheckBox();
        Label areaOut = new Label(), panelsOut = new Label(), clothOut = new Label(), priceOut = new Label(), costOut = new Label(), profitOut = new Label(), marginOut = new Label(), fileOut = new Label();
        ListView items = new ListView();
        ListView catalogItems = new ListView();
        ComboBox catalogSelect = new ComboBox();
        NumericUpDown catalogQty = Num(1m, 10000m, 1);
        ListBox history = new ListBox();
        FlowLayoutPanel leftFlow, rightFlow;
        GroupBox sourceCard, configCard, catalogCard, detailsCard, resultCard, historyCard, noteCard;
        Button chooseButton, quoteButton, saveButton, catalogAdd, catalogRemove;
        Label quoteHint, historyHint;
        string attachmentPath = "", attachmentName = "";
        decimal cost, sale;

        sealed class PriceRow
        {
            public string Name, Unit;
            public decimal Price;
            public PriceRow(string n, string u, decimal p) { Name = n; Unit = u; Price = p; }
            public override string ToString() { return Name + " · " + Price.ToString("N0", CultureInfo.GetCultureInfo("ru-RU")) + " ₽/" + Unit; }
        }

        sealed class AddedRow
        {
            public string Name, Unit;
            public decimal Quantity, Price;
            public AddedRow(string n, string u, decimal q, decimal p) { Name = n ?? ""; Unit = u ?? "шт"; Quantity = q; Price = p; }
            public decimal Sum { get { return Quantity * Price; } }
        }

        sealed class HistoryRecord
        {
            public string Date = "", Project = "", Customer = "", Address = "", Phone = "";
            public string AttachmentPath = "", AttachmentName = "";
            public decimal? Width, Height, Roll, Profile, Install, Sale, AreaOverride;
            public int FabricIndex;
            public bool Reserve = true;
            public bool Complete;
            public List<KeyValuePair<int, decimal>> Catalog = new List<KeyValuePair<int, decimal>>();
            public List<AddedRow> FreeRows = new List<AddedRow>();
        }

        readonly List<AddedRow> addedRows = new List<AddedRow>();
        readonly List<HistoryRecord> historyRecords = new List<HistoryRecord>();

        readonly PriceRow[] priceRows = new PriceRow[]{
            new PriceRow("Монтаж натяжного потолка MSD classic","м²",650m),
            new PriceRow("Монтаж натяжного потолка MSD Premium","м²",850m),
            new PriceRow("Монтаж натяжного потолка Bauf","м²",1300m),
            new PriceRow("Дополнительный угол (более 4 в комнате)","шт",200m),
            new PriceRow("Теневой профиль пластиковый","м",500m),
            new PriceRow("Внутренний угол пластикового теневого профиля","шт",300m),
            new PriceRow("Наружный угол пластикового теневого профиля","шт",500m),
            new PriceRow("Парящий потолок","м",2500m),
            new PriceRow("Теневой профиль алюминиевый","м",1200m),
            new PriceRow("Внутренний угол алюминиевого теневого профиля","шт",500m),
            new PriceRow("Наружный угол алюминиевого теневого профиля","шт",1000m),
            new PriceRow("Монтаж люстры (без сборки)","шт",750m),
            new PriceRow("Монтаж накладного светильника","шт",600m),
            new PriceRow("Монтаж подвесного светильника","шт",600m),
            new PriceRow("Монтаж встраиваемых светильников (внутренняя вклейка)","шт",700m),
            new PriceRow("Монтаж двойного встраиваемого светильника (внутренняя вклейка)","шт",1300m),
            new PriceRow("Ниша для шторы с карнизом, Г-профиль","м",3000m),
            new PriceRow("Ниша для шторы с карнизом, П-профиль","м",4000m),
            new PriceRow("Подсветка штор","м",1000m),
            new PriceRow("Световая линия","м",4000m),
            new PriceRow("Монтаж встраиваемого светильника","шт",350m),
            new PriceRow("Монтаж встраиваемого светильника с внутренней вклейкой","шт",750m),
            new PriceRow("Монтаж накладного трека","м",1200m),
            new PriceRow("Монтаж встраиваемого трека","шт",2500m),
            new PriceRow("Монтаж магнитного трека","шт",4500m),
            new PriceRow("Монтаж диффузора с вытяжкой","шт",3500m),
            new PriceRow("Монтаж закладной","м",1400m)
        };

        string historyFile = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EcoRaschet", "history.tsv");

        static NumericUpDown Num(decimal value, decimal max, int decimals)
        {
            return new NumericUpDown
            {
                Minimum = 0,
                Maximum = max,
                DecimalPlaces = decimals,
                Value = value,
                Increment = decimals == 0 ? 100m : .1m,
                ThousandsSeparator = true,
                Width = 190,
                Font = new Font("Segoe UI", 10)
            };
        }

        public MainForm()
        {
            Text = "ЭкоРасчёт — проекты";
            StartPosition = FormStartPosition.CenterScreen;
            Size = new Size(1320, 860);
            MinimumSize = new Size(1180, 720);
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);
            BackColor = pale;
            Font = new Font("Segoe UI", 10);

            Panel shell = new Panel { Dock = DockStyle.Fill, BackColor = pale };
            Controls.Add(shell);
            Panel main = new Panel { Dock = DockStyle.Fill, BackColor = pale, Padding = new Padding(230, 0, 0, 0) };
            shell.Controls.Add(main);
            Panel sidebar = new Panel { Dock = DockStyle.Left, Width = 230, BackColor = forest };
            shell.Controls.Add(sidebar);
            sidebar.BringToFront();

            Label brand = new Label { Text = "◈  ЭкоРасчёт", Dock = DockStyle.Top, Height = 76, ForeColor = Color.White, Font = new Font("Segoe UI", 17, FontStyle.Bold), TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(20, 0, 0, 0) };
            sidebar.Controls.Add(brand);

            Button nav1 = Nav("▦   Новый расчёт", true);
            nav1.SetBounds(12, 98, 206, 42);
            nav1.Click += ResetProject;
            sidebar.Controls.Add(nav1);

            Button nav2 = Nav("◷   История проектов", false);
            nav2.SetBounds(12, 148, 206, 42);
            nav2.Click += delegate { history.Focus(); };
            sidebar.Controls.Add(nav2);

            Button nav3 = Nav("▤   Прайс-лист", false);
            nav3.SetBounds(12, 198, 206, 42);
            nav3.Click += delegate { catalogCard.Focus(); catalogSelect.Focus(); };
            sidebar.Controls.Add(nav3);

            Button nav5 = Nav("▣   Заказы клиентов", false);
            nav5.SetBounds(12, 298, 206, 42);
            nav5.Click += delegate { using (OrderCenterForm f = new OrderCenterForm()) f.ShowDialog(this); };
            sidebar.Controls.Add(nav5);

            Button nav4 = Nav("⚙   Настройки", false);
            nav4.SetBounds(12, 248, 206, 42);
            nav4.Click += delegate { using (SettingsForm sf = new SettingsForm()) sf.ShowDialog(this); };
            sidebar.Controls.Add(nav4);

            Label footer = new Label { Text = "Прототип · текстильные стены\r\nЭкоПотолки", Dock = DockStyle.Bottom, Height = 58, ForeColor = Color.FromArgb(165, 188, 175), Font = new Font("Segoe UI", 8), Padding = new Padding(18, 0, 0, 8), TextAlign = ContentAlignment.MiddleLeft };
            sidebar.Controls.Add(footer);

            TableLayoutPanel mainGrid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, BackColor = pale };
            mainGrid.RowStyles.Add(new RowStyle(SizeType.Absolute, 66));
            mainGrid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            main.Controls.Add(mainGrid);

            Panel topbar = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
            Label crumb = new Label { Text = "Проекты  /  Новый расчёт", Dock = DockStyle.Left, Width = 420, ForeColor = Color.FromArgb(100, 115, 105), TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(26, 0, 0, 0) };
            Label user = new Label { Text = "Специалист   ●", Dock = DockStyle.Right, Width = 180, ForeColor = forest, TextAlign = ContentAlignment.MiddleCenter };
            topbar.Controls.Add(user);
            topbar.Controls.Add(crumb);
            mainGrid.Controls.Add(topbar, 0, 0);

            TableLayoutPanel columns = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = pale, Padding = new Padding(0) };
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 64));
            columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 36));
            columns.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            mainGrid.Controls.Add(columns, 0, 1);

            leftFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(20, 18, 10, 16), BackColor = pale };
            rightFlow = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(10, 18, 18, 16), BackColor = pale };
            columns.Controls.Add(leftFlow, 0, 0);
            columns.Controls.Add(rightFlow, 1, 0);

            Label pageTitle = new Label { Text = "Расчёт проекта", Font = new Font("Segoe UI", 20, FontStyle.Bold), ForeColor = Color.FromArgb(23, 37, 31), AutoSize = true, Margin = new Padding(2, 0, 0, 0) };
            Label intro = new Label { Text = "Загрузите фото замерного листа или чертёж — данные подставятся в расчёт.", Font = new Font("Segoe UI", 9), ForeColor = Color.Gray, AutoSize = true, Margin = new Padding(2, 0, 0, 10) };
            leftFlow.Controls.Add(pageTitle);
            leftFlow.Controls.Add(intro);

            sourceCard = Box("ИСХОДНЫЕ ДАННЫЕ", 590, 412);
            int y = 34;
            y = AddRow(sourceCard, "Название проекта", project, y);
            project.Text = "Гостиная · объект 01";
            y = AddRow(sourceCard, "Заказчик", customer, y);
            y = AddRow(sourceCard, "Адрес", address, y);
            y = AddRow(sourceCard, "Телефон", phone, y);
            y = AddRow(sourceCard, "Ширина стены, м", width, y);
            y = AddRow(sourceCard, "Высота стены, м", height, y);
            y = AddRow(sourceCard, "Площадь по замеру, м²", areaOverride, y);

            chooseButton = Btn("＋  Приложить замерный лист, чертёж или изображение", false);
            chooseButton.SetBounds(190, y + 2, 370, 34);
            chooseButton.Click += ChooseFile;
            sourceCard.Controls.Add(chooseButton);
            fileOut = new Label { Text = "Замерный лист не приложен", AutoSize = false, AutoEllipsis = true, ForeColor = Color.DimGray, Tag = "fileLabel", TextAlign = ContentAlignment.MiddleLeft };
            fileOut.SetBounds(190, y + 38, 370, 22);
            sourceCard.Controls.Add(fileOut);
            leftFlow.Controls.Add(sourceCard);

            configCard = Box("МАТЕРИАЛЫ И НОРМЫ", 590, 285);
            y = 34;
            y = AddRow(configCard, "Ширина рулона, м", roll, y);
            fabric.DropDownStyle = ComboBoxStyle.DropDownList;
            fabric.Items.AddRange(new object[] { "Текстиль стандарт · 1 800 ₽/м²", "Текстиль премиум · 2 600 ₽/м²", "Акустический · 3 200 ₽/м²" });
            fabric.SelectedIndex = 0;
            y = AddRow(configCard, "Ткань", fabric, y);
            y = AddRow(configCard, "Профиль, ₽/пог. м", profile, y);
            y = AddRow(configCard, "Монтаж, ₽/м²", install, y);
            reserve.Text = "Запас на раскрой · 10%";
            reserve.Checked = true;
            reserve.AutoSize = true;
            reserve.SetBounds(190, y + 6, 300, 24);
            configCard.Controls.Add(reserve);
            leftFlow.Controls.Add(configCard);

            catalogCard = Box("ПОЗИЦИИ ИЗ ПРАЙСА: ПОТОЛКИ И СВЕТ", 590, 250);
            catalogSelect.DropDownStyle = ComboBoxStyle.DropDownList;
            catalogSelect.Items.AddRange(priceRows);
            catalogSelect.SelectedIndex = 0;
            catalogSelect.SetBounds(16, 32, 390, 30);
            catalogCard.Controls.Add(catalogSelect);
            catalogQty.SetBounds(414, 32, 95, 30);
            catalogCard.Controls.Add(catalogQty);
            catalogAdd = Btn("Добавить", true);
            catalogAdd.SetBounds(516, 32, 60, 30);
            catalogAdd.Click += AddCatalogRow;
            catalogCard.Controls.Add(catalogAdd);
            catalogRemove = Btn("Удалить выбранную", false);
            catalogRemove.SetBounds(16, 68, 180, 28);
            catalogRemove.Click += RemoveCatalogRow;
            catalogCard.Controls.Add(catalogRemove);
            catalogItems.SetBounds(16, 101, 560, 130);
            catalogItems.View = View.Details;
            catalogItems.FullRowSelect = true;
            catalogItems.GridLines = true;
            catalogItems.Columns.Add("Позиция", 285);
            catalogItems.Columns.Add("Количество", 90);
            catalogItems.Columns.Add("Цена", 85);
            catalogItems.Columns.Add("Сумма", 90);
            catalogCard.Controls.Add(catalogItems);
            leftFlow.Controls.Add(catalogCard);

            detailsCard = Box("МАТЕРИАЛЫ И РАБОТЫ", 590, 240);
            AddMetric(detailsCard, "ПЛОЩАДЬ СТЕНЫ", areaOut, 12);
            AddMetric(detailsCard, "ПОЛОТНА ТКАНИ", panelsOut, 202);
            AddMetric(detailsCard, "ТКАНЬ С ЗАПАСОМ", clothOut, 392);
            items.SetBounds(15, 100, 560, 125);
            items.View = View.Details;
            items.FullRowSelect = true;
            items.GridLines = false;
            items.BorderStyle = BorderStyle.None;
            items.Columns.Add("Позиция", 240);
            items.Columns.Add("Количество", 150);
            items.Columns.Add("Сумма", 150);
            detailsCard.Controls.Add(items);
            leftFlow.Controls.Add(detailsCard);

            resultCard = Box("ИТОГ РАСЧЁТА", 350, 340);
            Label caption = new Label { Text = "Цена для клиента", AutoSize = true, ForeColor = Color.DimGray, Tag = "priceCaption" };
            caption.SetBounds(18, 38, 310, 24);
            resultCard.Controls.Add(caption);
            priceOut = new Label { AutoSize = true, Font = new Font("Segoe UI", 25, FontStyle.Bold), ForeColor = forest };
            priceOut.SetBounds(18, 65, 310, 42);
            resultCard.Controls.Add(priceOut);
            Summary(resultCard, "Себестоимость стены", costOut, 115);
            Summary(resultCard, "Прибыль стены", profitOut, 145);
            Summary(resultCard, "Маржа стены", marginOut, 175);
            quoteButton = Btn("Сформировать КП", true);
            quoteButton.SetBounds(18, 215, 150, 38);
            quoteButton.Click += CreateQuote;
            resultCard.Controls.Add(quoteButton);
            saveButton = Btn("Сохранить проект", false);
            saveButton.SetBounds(176, 215, 155, 38);
            saveButton.Click += SaveProject;
            resultCard.Controls.Add(saveButton);
            quoteHint = new Label { Text = "Себестоимость, прибыль и маржа здесь рассчитаны для текстильной стены. Себестоимости позиций из прайса в файле нет.", AutoSize = true, MaximumSize = new Size(310, 0), ForeColor = Color.Gray };
            quoteHint.SetBounds(18, 263, 310, 50);
            resultCard.Controls.Add(quoteHint);
            rightFlow.Controls.Add(resultCard);

            historyCard = Box("ИСТОРИЯ ПРОЕКТОВ", 350, 230);
            history.SetBounds(14, 34, 320, 152);
            history.Font = new Font("Segoe UI", 9);
            history.DoubleClick += HistoryDoubleClick;
            historyCard.Controls.Add(history);
            historyHint = new Label { Text = "Двойной клик по записи — загрузить проект", AutoSize = false, ForeColor = Color.Gray, Font = new Font("Segoe UI", 8), TextAlign = ContentAlignment.MiddleLeft };
            historyHint.SetBounds(16, 192, 320, 20);
            historyCard.Controls.Add(historyHint);
            rightFlow.Controls.Add(historyCard);

            noteCard = Box("КАК СЧИТАЕТСЯ", 350, 150);
            Label math = new Label { Text = "Площадь = ширина × высота. Если указана «Площадь по замеру» (не 0), расчёт идёт по ней. Профиль — по периметру. Ткань учитывает запас и ширину рулона. Фото замерных листов распознаёт Яндекс Vision OCR (Настройки).", AutoSize = true, MaximumSize = new Size(310, 0), ForeColor = Color.DimGray };
            math.SetBounds(15, 35, 310, 100);
            noteCard.Controls.Add(math);
            rightFlow.Controls.Add(noteCard);

            leftFlow.SizeChanged += delegate { FitLayout(); };
            rightFlow.SizeChanged += delegate { FitLayout(); };
            Load += delegate { FitLayout(); };

            width.ValueChanged += Changed;
            height.ValueChanged += Changed;
            roll.ValueChanged += Changed;
            profile.ValueChanged += Changed;
            install.ValueChanged += Changed;
            fabric.SelectedIndexChanged += Changed;
            reserve.CheckedChanged += Changed;
            project.TextChanged += Changed;
            areaOverride.ValueChanged += Changed;

            LoadHistory();
            UpdateAttachmentLabel();
            Calculate();
        }

        static Button Nav(string text, bool active)
        {
            Button b = new Button
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(12, 0, 0, 0),
                BackColor = active ? Color.FromArgb(43, 63, 54) : Color.FromArgb(20, 49, 39),
                ForeColor = active ? Color.White : Color.FromArgb(181, 198, 188),
                Font = new Font("Segoe UI", 9),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderSize = 0;
            return b;
        }

        void AddMetric(Control parent, string title, Label value, int x)
        {
            Panel box = new Panel { BackColor = Color.FromArgb(247, 249, 246), Tag = "metric" };
            box.SetBounds(x, 30, 180, 58);
            Label caption = new Label { Text = title, Dock = DockStyle.Top, Height = 21, Font = new Font("Segoe UI", 7, FontStyle.Bold), ForeColor = Color.Gray };
            value.Dock = DockStyle.Fill;
            value.Font = new Font("Segoe UI", 12, FontStyle.Bold);
            value.ForeColor = forest;
            box.Controls.Add(value);
            box.Controls.Add(caption);
            parent.Controls.Add(box);
        }

        static GroupBox Box(string text, int w, int h)
        {
            return new GroupBox { Text = text, Width = w, Height = h, Font = new Font("Segoe UI", 9, FontStyle.Bold), ForeColor = Color.FromArgb(23, 121, 91), BackColor = Color.White, Padding = new Padding(12), Margin = new Padding(0, 0, 0, 14) };
        }

        int AddRow(Control parent, string label, Control field, int y)
        {
            Label l = new Label { Text = label, ForeColor = Color.FromArgb(75, 90, 81), Font = new Font("Segoe UI", 9), TextAlign = ContentAlignment.MiddleLeft };
            l.Tag = "rowLabel";
            l.SetBounds(18, y + 2, 160, 29);
            parent.Controls.Add(l);
            field.Tag = "rowField";
            field.SetBounds(190, y, 370, 30);
            field.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            if (field is NumericUpDown) field.Width = 190;
            else if (field is TextBox) { field.Width = 370; field.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; field.Font = new Font("Segoe UI", 10); }
            else if (field is ComboBox) { field.Width = 370; field.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right; }
            parent.Controls.Add(field);
            return y + 43;
        }

        static int Summary(Control parent, string title, Label value, int y)
        {
            Label l = new Label { Text = title, AutoSize = true, ForeColor = Color.DimGray };
            l.Tag = "summaryLabel";
            l.SetBounds(18, y, 170, 25);
            value.Tag = "summaryValue";
            value.AutoSize = true;
            value.Font = new Font("Segoe UI", 10, FontStyle.Bold);
            value.TextAlign = ContentAlignment.MiddleRight;
            value.SetBounds(190, y, 140, 25);
            parent.Controls.Add(l);
            parent.Controls.Add(value);
            return y + 30;
        }

        static Button Btn(string text, bool primary)
        {
            Button b = new Button
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                BackColor = primary ? Color.FromArgb(23, 121, 91) : Color.White,
                ForeColor = primary ? Color.White : Color.FromArgb(20, 49, 39),
                Font = new Font("Segoe UI", 9, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderColor = Color.FromArgb(23, 121, 91);
            return b;
        }

        void FitLayout()
        {
            if (leftFlow == null || rightFlow == null || sourceCard == null) return;
            int lw = Math.Max(520, leftFlow.ClientSize.Width - 18);
            sourceCard.Width = lw; configCard.Width = lw; catalogCard.Width = lw; detailsCard.Width = lw;
            foreach (Control c in sourceCard.Controls)
            {
                if (c.Tag is string && ((string)c.Tag) == "rowLabel") c.Width = 160;
                if (c.Tag is string && ((string)c.Tag) == "rowField") { c.Left = 190; if (c is TextBox || c is ComboBox) c.Width = lw - 215; }
            }
            foreach (Control c in configCard.Controls)
            {
                if (c.Tag is string && ((string)c.Tag) == "rowLabel") c.Width = 160;
                if (c.Tag is string && ((string)c.Tag) == "rowField") { c.Left = 190; if (c is TextBox || c is ComboBox) c.Width = lw - 215; }
            }
            chooseButton.Width = lw - 220;
            fileOut.Width = lw - 220;
            reserve.Left = 190;
            catalogSelect.Width = lw - 220;
            catalogQty.Left = lw - 160;
            catalogAdd.Left = lw - 58;
            catalogItems.Width = lw - 32;
            int c1 = lw - 330;
            catalogItems.Columns[0].Width = Math.Max(160, c1);
            catalogItems.Columns[1].Width = 88;
            catalogItems.Columns[2].Width = 88;
            catalogItems.Columns[3].Width = 88;
            int metricWidth = Math.Max(120, (lw - 48) / 3);
            int mx = 12;
            foreach (Control c in detailsCard.Controls)
            {
                if (c.Tag is string && ((string)c.Tag) == "metric") { c.Left = mx; c.Width = metricWidth; mx += metricWidth + 8; }
            }
            items.Width = lw - 30;
            int rw = Math.Max(300, rightFlow.ClientSize.Width - 14);
            resultCard.Width = rw; historyCard.Width = rw; noteCard.Width = rw;
            history.Width = rw - 30;
            historyHint.Width = rw - 30;
            foreach (Control c in resultCard.Controls)
            {
                if (c.Tag is string && ((string)c.Tag) == "summaryLabel") { c.Left = 18; c.Width = Math.Max(120, (rw - 48) / 2); }
                if (c.Tag is string && ((string)c.Tag) == "summaryValue") { c.Left = rw / 2; c.Width = Math.Max(100, rw / 2 - 28); }
            }
            priceOut.Width = rw - 36;
            quoteHint.MaximumSize = new Size(rw - 36, 0);
            quoteHint.Width = rw - 36;
            int bw = (rw - 54) / 2;
            if (bw >= 130)
            {
                quoteButton.SetBounds(18, 215, bw, 38);
                saveButton.SetBounds(27 + bw, 215, bw, 38);
                quoteHint.SetBounds(18, 263, rw - 36, 52);
                resultCard.Height = 330;
            }
            else
            {
                quoteButton.SetBounds(18, 215, rw - 36, 36);
                saveButton.SetBounds(18, 258, rw - 36, 36);
                quoteHint.SetBounds(18, 303, rw - 36, 54);
                resultCard.Height = 372;
            }
        }

        void Changed(object sender, EventArgs e) { Calculate(); }

        decimal FabricPrice() { return fabric.SelectedIndex == 1 ? 2600m : fabric.SelectedIndex == 2 ? 3200m : 1800m; }

        static string Money(decimal n) { return string.Format(CultureInfo.GetCultureInfo("ru-RU"), "{0:N0} ₽", n); }

        void Calculate()
        {
            decimal w = width.Value, h = height.Value, r = roll.Value;
            decimal area = areaOverride.Value > 0m ? areaOverride.Value : w * h;
            int panels = r > 0 ? (int)Math.Ceiling((double)(w / r)) : 0;
            decimal cloth = area * (reserve.Checked ? 1.1m : 1m);
            decimal perimeter = 2m * (w + h);
            decimal fabricCost = cloth * FabricPrice();
            decimal profileCost = perimeter * profile.Value;
            decimal work = area * install.Value;
            cost = fabricCost + profileCost + work;
            decimal baseSale = cost * 1.35m;
            decimal catalogTotal = 0;
            foreach (AddedRow a in addedRows) catalogTotal += a.Sum;
            sale = baseSale + catalogTotal;
            areaOut.Text = area.ToString("0.00") + " м²";
            panelsOut.Text = panels + " шт.";
            clothOut.Text = cloth.ToString("0.00") + " м²";
            priceOut.Text = Money(sale);
            items.Items.Clear();
            AddItem("Текстиль", cloth.ToString("0.00") + " м²", fabricCost);
            AddItem("Профиль по периметру", perimeter.ToString("0.0") + " м", profileCost);
            AddItem("Монтажные работы", area.ToString("0.00") + " м²", work);
            foreach (AddedRow a in addedRows) AddItem(a.Name, a.Quantity.ToString("0.##") + " " + a.Unit, a.Sum);
            costOut.Text = Money(cost);
            profitOut.Text = Money(baseSale - cost);
            marginOut.Text = (baseSale == 0 ? 0 : Math.Round((baseSale - cost) / baseSale * 100m)).ToString("0") + "%";
        }

        void AddCatalogRow(object sender, EventArgs e)
        {
            if (catalogSelect.SelectedIndex < 0) return;
            if (catalogQty.Value <= 0) return;
            PriceRow p = (PriceRow)catalogSelect.SelectedItem;
            addedRows.Add(new AddedRow(p.Name, p.Unit, catalogQty.Value, p.Price));
            RefreshCatalogRows();
            Calculate();
        }

        void RemoveCatalogRow(object sender, EventArgs e)
        {
            if (catalogItems.SelectedIndices.Count == 0) return;
            int i = catalogItems.SelectedIndices[0];
            if (i < 0 || i >= addedRows.Count) return;
            addedRows.RemoveAt(i);
            RefreshCatalogRows();
            Calculate();
        }

        void RefreshCatalogRows()
        {
            catalogItems.Items.Clear();
            foreach (AddedRow a in addedRows)
            {
                ListViewItem li = new ListViewItem(a.Name);
                li.SubItems.Add(a.Quantity.ToString("0.##") + " " + a.Unit);
                li.SubItems.Add(Money(a.Price));
                li.SubItems.Add(Money(a.Sum));
                catalogItems.Items.Add(li);
            }
        }

        void AddItem(string title, string amount, decimal sum)
        {
            ListViewItem item = new ListViewItem(title);
            item.SubItems.Add(amount);
            item.SubItems.Add(Money(sum));
            items.Items.Add(item);
        }

        static decimal Clamp(decimal v, NumericUpDown n)
        {
            if (v < n.Minimum) v = n.Minimum;
            if (v > n.Maximum) v = n.Maximum;
            return v;
        }

        void ResetProject(object sender, EventArgs e)
        {
            project.Text = "Новый проект";
            customer.Clear();
            address.Clear();
            phone.Clear();
            width.Value = width.Minimum;
            height.Value = height.Minimum;
            areaOverride.Value = 0m;
            roll.Value = 3.2m;
            fabric.SelectedIndex = 0;
            profile.Value = 1200m;
            install.Value = 450m;
            reserve.Checked = true;
            addedRows.Clear();
            RefreshCatalogRows();
            attachmentPath = "";
            attachmentName = "";
            UpdateAttachmentLabel();
            Calculate();
        }

        void UpdateAttachmentLabel()
        {
            if (attachmentPath.Length == 0 && attachmentName.Length == 0)
            {
                fileOut.Text = "Замерный лист не приложен";
                fileOut.ForeColor = Color.DimGray;
                return;
            }
            bool exists = attachmentPath.Length > 0 && File.Exists(attachmentPath);
            string name = attachmentName.Length > 0 ? attachmentName : Path.GetFileName(attachmentPath);
            fileOut.Text = (exists ? "Приложен файл: " : "Файл не найден: ") + name;
            fileOut.ForeColor = exists ? Color.DimGray : Color.Firebrick;
        }

        void ChooseFile(object sender, EventArgs e)
        {
            using (OpenFileDialog d = new OpenFileDialog())
            {
                d.Title = "Приложить замерный лист, чертёж или изображение";
                d.Filter = "Замерные листы, PDF и изображения|*.pdf;*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff|PDF-документы (*.pdf)|*.pdf|Изображения|*.jpg;*.jpeg;*.png;*.bmp;*.gif;*.tif;*.tiff|Все файлы|*.*";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                ImportFile(d.FileName);
            }
        }

        void ImportFile(string sourcePath)
        {
            using (ImportForm f = new ImportForm(sourcePath, width.Value, height.Value,
                customer.Text, address.Text, phone.Text, areaOverride.Value))
            {
                if (f.ShowDialog(this) != DialogResult.OK) return;

                string stored = "";
                try
                {
                    stored = AttachmentStore.Save(sourcePath);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Не удалось сохранить приложенный файл: " + ex.Message, "ЭкоРасчёт", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    if (!f.ApplyDimensions) return;
                }

                if (stored.Length > 0)
                {
                    attachmentPath = stored;
                    attachmentName = Path.GetFileName(sourcePath);
                }
                UpdateAttachmentLabel();

                if (f.ApplyDimensions)
                {
                    width.Value = Clamp(f.AppliedWidth, width);
                    height.Value = Clamp(f.AppliedHeight, height);
                    areaOverride.Value = Clamp(f.AreaValue, areaOverride);
                    customer.Text = f.Customer;
                    address.Text = f.Address;
                    phone.Text = f.Phone;
                    if (f.Items != null && f.Items.Count > 0)
                    {
                        foreach (SheetItem it in f.Items)
                            addedRows.Add(new AddedRow(it.Name, it.Unit, it.Qty, it.Price));
                        RefreshCatalogRows();
                    }
                    Calculate();
                }
            }
        }

        void CreateQuote(object sender, EventArgs e)
        {
            decimal area = areaOverride.Value > 0m ? areaOverride.Value : width.Value * height.Value;
            int panels = roll.Value > 0 ? (int)Math.Ceiling((double)(width.Value / roll.Value)) : 0;
            decimal cloth = area * (reserve.Checked ? 1.1m : 1m);
            string extra = "";
            if (addedRows.Count > 0)
            {
                extra = "\r\nПозиции из прайса и замерного листа:\r\n";
                foreach (AddedRow a in addedRows)
                    extra += a.Name + " — " + a.Quantity.ToString("0.##") + " " + a.Unit + " × " + Money(a.Price) + " = " + Money(a.Sum) + "\r\n";
            }
            string src = attachmentName.Length > 0 ? "\r\nЗамерный лист / чертёж: " + attachmentName : "";
            string contacts = "Заказчик: " + customer.Text
                + (address.Text.Trim().Length > 0 ? "\r\nАдрес: " + address.Text : "")
                + (phone.Text.Trim().Length > 0 ? "\r\nТелефон: " + phone.Text : "");
            string text = "КОММЕРЧЕСКОЕ ПРЕДЛОЖЕНИЕ\r\n\r\nПроект: " + project.Text + "\r\n" + contacts + src +
                "\r\nТекстильная стена: " + width.Value + " × " + height.Value + " м\r\nПлощадь" + (areaOverride.Value > 0m ? " (по замеру)" : "") + ": " + area.ToString("0.00") + " м²\r\nКоличество полотен: " + panels +
                "\r\nТкань с запасом: " + cloth.ToString("0.00") + " м²\r\n" + extra + "\r\nПредварительная стоимость: " + Money(sale) +
                "\r\n\r\nСебестоимость по позициям замера рассчитана по прайсу; итог и рентабельность требуют проверки специалистом.";
            using (SaveFileDialog d = new SaveFileDialog())
            {
                d.Filter = "Коммерческое предложение|*.txt";
                d.FileName = "КП_ЭкоРасчёт.txt";
                if (d.ShowDialog(this) != DialogResult.OK) return;
                try
                {
                    File.WriteAllText(d.FileName, text, new UTF8Encoding(true));
                    MessageBox.Show(this, "Коммерческое предложение сохранено.", "ЭкоРасчёт", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                catch (Exception ex)
                {
                    MessageBox.Show(this, "Не удалось сохранить файл: " + ex.Message, "ЭкоРасчёт", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                }
            }
        }

        int FindCatalogIndex(AddedRow a)
        {
            for (int i = 0; i < priceRows.Length; i++)
            {
                PriceRow p = priceRows[i];
                if (string.Equals(p.Name, a.Name, StringComparison.Ordinal) &&
                    string.Equals(p.Unit, a.Unit, StringComparison.Ordinal) &&
                    p.Price == a.Price)
                    return i;
            }
            return -1;
        }

        string EncodeCatalog()
        {
            StringBuilder sb = new StringBuilder();
            foreach (AddedRow a in addedRows)
            {
                int idx = FindCatalogIndex(a);
                if (idx < 0) continue;
                if (sb.Length > 0) sb.Append(';');
                sb.Append(idx.ToString(CultureInfo.InvariantCulture));
                sb.Append(':');
                sb.Append(a.Quantity.ToString("0.####", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        string EncodeFreeRows()
        {
            StringBuilder sb = new StringBuilder();
            foreach (AddedRow a in addedRows)
            {
                if (FindCatalogIndex(a) >= 0) continue;
                if (sb.Length > 0) sb.Append(';');
                sb.Append(Uri.EscapeDataString(a.Name ?? ""));
                sb.Append('~');
                sb.Append(a.Quantity.ToString("0.####", CultureInfo.InvariantCulture));
                sb.Append('~');
                sb.Append(Uri.EscapeDataString(a.Unit ?? ""));
                sb.Append('~');
                sb.Append(a.Price.ToString("0.####", CultureInfo.InvariantCulture));
            }
            return sb.ToString();
        }

        static List<AddedRow> DecodeFreeRows(string s)
        {
            List<AddedRow> list = new List<AddedRow>();
            if (string.IsNullOrEmpty(s)) return list;
            foreach (string part in s.Split(';'))
            {
                string[] f = part.Split('~');
                if (f.Length < 4) continue;
                decimal q, pr;
                if (!decimal.TryParse(f[1], NumberStyles.Float, CultureInfo.InvariantCulture, out q)) continue;
                if (!decimal.TryParse(f[3], NumberStyles.Float, CultureInfo.InvariantCulture, out pr)) continue;
                string name, unit;
                try { name = Uri.UnescapeDataString(f[0]).Trim(); unit = Uri.UnescapeDataString(f[2]).Trim(); }
                catch { continue; }
                if (name.Length == 0) continue;
                if (unit.Length == 0) unit = "шт";
                list.Add(new AddedRow(name, unit, q, pr));
            }
            return list;
        }

        HistoryRecord BuildCurrentRecord()
        {
            HistoryRecord rec = new HistoryRecord();
            rec.Date = DateTime.Now.ToString("yyyy-MM-dd HH:mm");
            rec.Project = project.Text;
            rec.Customer = customer.Text;
            rec.Address = address.Text;
            rec.Phone = phone.Text;
            rec.Sale = sale;
            rec.Width = width.Value;
            rec.Height = height.Value;
            rec.Roll = roll.Value;
            rec.FabricIndex = fabric.SelectedIndex;
            rec.Profile = profile.Value;
            rec.Install = install.Value;
            rec.Reserve = reserve.Checked;
            if (areaOverride.Value > 0m) rec.AreaOverride = areaOverride.Value;
            rec.AttachmentPath = attachmentPath ?? "";
            rec.AttachmentName = attachmentName ?? "";
            rec.Complete = true;
            foreach (AddedRow a in addedRows)
            {
                int idx = FindCatalogIndex(a);
                if (idx >= 0) rec.Catalog.Add(new KeyValuePair<int, decimal>(idx, a.Quantity));
                else rec.FreeRows.Add(new AddedRow(a.Name, a.Unit, a.Quantity, a.Price));
            }
            return rec;
        }

        void SaveProject(object sender, EventArgs e)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(historyFile));
                HistoryRecord rec = BuildCurrentRecord();
                decimal area = areaOverride.Value > 0m ? areaOverride.Value : width.Value * height.Value;
                string line = string.Join("\t", new string[] {
                    rec.Date,
                    Clean(rec.Project), Clean(rec.Customer),
                    area.ToString(CultureInfo.InvariantCulture),
                    sale.ToString(CultureInfo.InvariantCulture),
                    rec.Width.Value.ToString(CultureInfo.InvariantCulture),
                    rec.Height.Value.ToString(CultureInfo.InvariantCulture),
                    rec.Roll.Value.ToString(CultureInfo.InvariantCulture),
                    rec.FabricIndex.ToString(CultureInfo.InvariantCulture),
                    rec.Profile.Value.ToString(CultureInfo.InvariantCulture),
                    rec.Install.Value.ToString(CultureInfo.InvariantCulture),
                    rec.Reserve ? "1" : "0",
                    Clean(rec.AttachmentPath), EncodeCatalog(), Clean(rec.AttachmentName),
                    Clean(rec.Address), Clean(rec.Phone),
                    rec.AreaOverride.HasValue ? rec.AreaOverride.Value.ToString(CultureInfo.InvariantCulture) : "",
                    EncodeFreeRows()
                });
                File.AppendAllText(historyFile, line + Environment.NewLine, new UTF8Encoding(false));
                historyRecords.Insert(0, rec);
                history.Items.Insert(0, DateTime.Now.ToString("dd.MM.yyyy") + " · " + project.Text + " · " + Money(sale));
                MessageBox.Show(this, "Проект сохранён в истории на этом компьютере.", "ЭкоРасчёт", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "Не удалось сохранить проект: " + ex.Message, "ЭкоРасчёт", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        static string Clean(string s)
        {
            if (s == null) return "";
            return s.Replace("\t", " ").Replace("\r", " ").Replace("\n", " ");
        }

        HistoryRecord ParseRecord(string[] p)
        {
            HistoryRecord rec = new HistoryRecord();
            rec.Date = p[0];
            rec.Project = p[1];
            rec.Customer = p[2];
            decimal saleVal;
            if (p.Length > 4 && decimal.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out saleVal))
                rec.Sale = saleVal;
            if (p.Length < 13)
                return rec;

            decimal w, h, r, pr, ins;
            if (decimal.TryParse(p[5], NumberStyles.Float, CultureInfo.InvariantCulture, out w)) rec.Width = w;
            if (decimal.TryParse(p[6], NumberStyles.Float, CultureInfo.InvariantCulture, out h)) rec.Height = h;
            if (decimal.TryParse(p[7], NumberStyles.Float, CultureInfo.InvariantCulture, out r)) rec.Roll = r;
            int fi;
            if (int.TryParse(p[8], NumberStyles.Integer, CultureInfo.InvariantCulture, out fi)) rec.FabricIndex = fi;
            if (decimal.TryParse(p[9], NumberStyles.Float, CultureInfo.InvariantCulture, out pr)) rec.Profile = pr;
            if (decimal.TryParse(p[10], NumberStyles.Float, CultureInfo.InvariantCulture, out ins)) rec.Install = ins;
            rec.Reserve = p[11] != "0";
            rec.AttachmentPath = p[12] ?? "";
            if (p.Length > 13 && !string.IsNullOrEmpty(p[13]))
            {
                foreach (string part in p[13].Split(';'))
                {
                    string[] kv = part.Split(':');
                    int idx;
                    decimal q;
                    if (kv.Length == 2 &&
                        int.TryParse(kv[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out idx) &&
                        idx >= 0 && idx < priceRows.Length &&
                        decimal.TryParse(kv[1], NumberStyles.Float, CultureInfo.InvariantCulture, out q) && q > 0)
                        rec.Catalog.Add(new KeyValuePair<int, decimal>(idx, q));
                }
            }
            if (p.Length > 14)
                rec.AttachmentName = p[14] ?? "";
            else if (rec.AttachmentPath.Length > 0)
                rec.AttachmentName = Path.GetFileName(rec.AttachmentPath);
            if (p.Length > 15) rec.Address = p[15] ?? "";
            if (p.Length > 16) rec.Phone = p[16] ?? "";
            if (p.Length > 17 && p[17].Length > 0)
            {
                decimal ao;
                if (decimal.TryParse(p[17], NumberStyles.Float, CultureInfo.InvariantCulture, out ao) && ao > 0m)
                    rec.AreaOverride = ao;
            }
            if (p.Length > 18) rec.FreeRows = DecodeFreeRows(p[18]);

            rec.Complete = rec.Width.HasValue && rec.Height.HasValue;
            return rec;
        }

        void LoadHistory()
        {
            try
            {
                if (!File.Exists(historyFile)) return;
                string[] lines = File.ReadAllLines(historyFile);
                for (int i = lines.Length - 1; i >= 0; i--)
                {
                    string[] p = lines[i].Split('\t');
                    if (p.Length < 5) continue;
                    decimal area, saleVal;
                    if (!decimal.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out area)) continue;
                    if (!decimal.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out saleVal)) continue;
                    historyRecords.Add(ParseRecord(p));
                    history.Items.Add(p[0] + " · " + p[1] + " · " + Money(saleVal));
                }
            }
            catch (Exception) { }
        }

        void HistoryDoubleClick(object sender, EventArgs e)
        {
            int i = history.SelectedIndex;
            if (i < 0 || i >= historyRecords.Count) return;
            HistoryRecord rec = historyRecords[i];

            project.Text = rec.Project;
            customer.Text = rec.Customer;

            if (!rec.Complete)
            {
                MessageBox.Show(this, "Запись сохранена старой версией приложения: параметры расчёта в ней не сохранены. Загружены только название проекта и клиент.",
                    "ЭкоРасчёт", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            address.Text = rec.Address ?? "";
            phone.Text = rec.Phone ?? "";
            areaOverride.Value = rec.AreaOverride.HasValue ? Clamp(rec.AreaOverride.Value, areaOverride) : 0m;
            width.Value = Clamp(rec.Width.Value, width);
            height.Value = Clamp(rec.Height.Value, height);
            if (rec.Roll.HasValue) roll.Value = Clamp(rec.Roll.Value, roll);
            if (rec.FabricIndex >= 0 && rec.FabricIndex < fabric.Items.Count) fabric.SelectedIndex = rec.FabricIndex;
            if (rec.Profile.HasValue) profile.Value = Clamp(rec.Profile.Value, profile);
            if (rec.Install.HasValue) install.Value = Clamp(rec.Install.Value, install);
            reserve.Checked = rec.Reserve;

            addedRows.Clear();
            foreach (KeyValuePair<int, decimal> kv in rec.Catalog)
                addedRows.Add(new AddedRow(priceRows[kv.Key].Name, priceRows[kv.Key].Unit, kv.Value, priceRows[kv.Key].Price));
            foreach (AddedRow f in rec.FreeRows)
                addedRows.Add(new AddedRow(f.Name, f.Unit, f.Quantity, f.Price));
            RefreshCatalogRows();

            attachmentPath = rec.AttachmentPath ?? "";
            attachmentName = rec.AttachmentName ?? "";
            UpdateAttachmentLabel();
            Calculate();
        }
    }
}

namespace EcoRaschetDesktop
{
    sealed class DemoOrder
    {
        public int Id {get;set;} public string Customer {get;set;}=""; public string Project {get;set;}=""; public string Phone {get;set;}="";
        public decimal Width {get;set;} public decimal Height {get;set;} public string Notes {get;set;}=""; public DateTime Created {get;set;}
        public string Status {get;set;}="Новый"; public string Drawing {get;set;}="";
    }
    sealed class OrderCenterForm : Form
    {
        readonly List<DemoOrder> orders=new List<DemoOrder>(); readonly string root=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"EcoRaschet","orders");
        readonly Panel body=new Panel(); int page=0; readonly Color green=Color.FromArgb(23,121,91),forest=Color.FromArgb(20,49,39);
        public OrderCenterForm(){Text="ЭкоРасчёт — заказы";StartPosition=FormStartPosition.CenterParent;Size=new Size(900,620);MinimumSize=new Size(760,520);BackColor=Color.FromArgb(244,247,243);Font=new Font("Segoe UI",10);Directory.CreateDirectory(root);LoadData();var head=new Panel{Dock=DockStyle.Top,Height=68,BackColor=forest};Controls.Add(head);head.Controls.Add(new Label{Text="Заказы клиентов",ForeColor=Color.White,Font=new Font("Segoe UI",16,FontStyle.Bold),AutoSize=true,Location=new Point(24,18)});var customerTab=Button("Оставить заказ",true);customerTab.Size=new Size(155,34);customerTab.Location=new Point(Width-355,17);var employeeTab=Button("Очередь сотрудника",false);employeeTab.Size=new Size(175,34);employeeTab.Location=new Point(Width-190,17);head.Controls.Add(customerTab);head.Controls.Add(employeeTab);head.Resize+=delegate{customerTab.Left=head.ClientSize.Width-355;employeeTab.Left=head.ClientSize.Width-190;};body.Dock=DockStyle.Fill;body.Padding=new Padding(24);Controls.Add(body);customerTab.Click+=delegate{page=0;Render();};employeeTab.Click+=delegate{page=1;Render();};Render();}
        void Render(){body.Controls.Clear();if(page==0)Customer();else Employee();}
        void Customer(){body.Controls.Add(new Label{Text="Новый заказ",Font=new Font("Segoe UI",18,FontStyle.Bold),ForeColor=forest,AutoSize=true,Location=new Point(24,20)});var grid=new TableLayoutPanel{Location=new Point(24,70),Size=new Size(body.ClientSize.Width-48,280),Anchor=AnchorStyles.Top|AnchorStyles.Left|AnchorStyles.Right,ColumnCount=2,RowCount=6};grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute,180));grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent,100));string[] labels={"Имя заказчика","Название проекта","Телефон","Ширина потолка, м","Длина потолка, м","Комментарий"};var fields=new Control[]{new TextBox(),new TextBox(),new TextBox(),new NumericUpDown{Minimum=.1m,Maximum=100,DecimalPlaces=1,Value=5.2m},new NumericUpDown{Minimum=.1m,Maximum=100,DecimalPlaces=1,Value=2.8m},new TextBox{Multiline=true,Height=56,ScrollBars=ScrollBars.Vertical}};for(int i=0;i<labels.Length;i++){grid.RowStyles.Add(new RowStyle(SizeType.Absolute,i==5?70:40));grid.Controls.Add(new Label{Text=labels[i],Dock=DockStyle.Fill,TextAlign=ContentAlignment.MiddleLeft},0,i);grid.Controls.Add(fields[i],1,i);fields[i].Dock=DockStyle.Fill;}body.Controls.Add(grid);var send=Button("Отправить заказ",true);send.Location=new Point(24,370);send.Size=new Size(200,42);body.Controls.Add(send);send.Click+=delegate{if(string.IsNullOrWhiteSpace(((TextBox)fields[0]).Text)||string.IsNullOrWhiteSpace(((TextBox)fields[1]).Text)){MessageBox.Show("Укажите имя и название проекта.");return;}orders.Add(new DemoOrder{Id=orders.Count==0?1:orders.Max(x=>x.Id)+1,Customer=((TextBox)fields[0]).Text.Trim(),Project=((TextBox)fields[1]).Text.Trim(),Phone=((TextBox)fields[2]).Text.Trim(),Width=((NumericUpDown)fields[3]).Value,Height=((NumericUpDown)fields[4]).Value,Notes=((TextBox)fields[5]).Text,Created=DateTime.Now});Save();MessageBox.Show("Заказ появился в очереди сотрудника этого компьютера.");Render();};}
        void Employee(){body.Controls.Add(new Label{Text="Входящие заказы",Font=new Font("Segoe UI",18,FontStyle.Bold),ForeColor=forest,AutoSize=true,Location=new Point(24,20)});var list=new ListBox{Location=new Point(24,68),Size=new Size(300,body.ClientSize.Height-100),Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left};var info=new TextBox{Location=new Point(348,68),Size=new Size(body.ClientSize.Width-372,body.ClientSize.Height-166),Anchor=AnchorStyles.Top|AnchorStyles.Bottom|AnchorStyles.Left|AnchorStyles.Right,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical,BackColor=Color.White};var reply=Button("Прикрепить чертёж",true);reply.Location=new Point(348,body.ClientSize.Height-82);reply.Size=new Size(210,40);reply.Anchor=AnchorStyles.Bottom|AnchorStyles.Left;var view=Button("Просмотреть чертёж",false);view.Location=new Point(568,body.ClientSize.Height-82);view.Size=new Size(160,40);view.Anchor=AnchorStyles.Bottom|AnchorStyles.Left;var done=Button("Выполнен",false);done.Location=new Point(738,body.ClientSize.Height-82);done.Size=new Size(105,40);done.Anchor=AnchorStyles.Bottom|AnchorStyles.Left;var delete=Button("Удалить",false);delete.Location=new Point(850,body.ClientSize.Height-82);delete.Size=new Size(85,40);delete.Anchor=AnchorStyles.Bottom|AnchorStyles.Left;body.Controls.Add(list);body.Controls.Add(info);body.Controls.Add(reply);body.Controls.Add(view);body.Controls.Add(done);body.Controls.Add(delete);Action refresh=delegate{list.Items.Clear();foreach(var o in orders)list.Items.Add("#"+o.Id+" · "+o.Project+" · "+o.Status);if(list.Items.Count>0)list.SelectedIndex=0;};done.Click+=delegate{if(list.SelectedIndex<0)return;orders[list.SelectedIndex].Status="Выполнен";Save();int idx=list.SelectedIndex;refresh();list.SelectedIndex=idx;};delete.Click+=delegate{if(list.SelectedIndex<0)return;var selected=orders[list.SelectedIndex];if(MessageBox.Show("Удалить заказ №"+selected.Id+"?","Удаление заказа",MessageBoxButtons.YesNo,MessageBoxIcon.Question)!=DialogResult.Yes)return;if(!string.IsNullOrEmpty(selected.Drawing)&&File.Exists(selected.Drawing))File.Delete(selected.Drawing);orders.RemoveAt(list.SelectedIndex);Save();refresh();info.Clear();};view.Click+=delegate{if(list.SelectedIndex<0){MessageBox.Show("Выберите заказ.");return;}var o=orders[list.SelectedIndex];if(string.IsNullOrEmpty(o.Drawing)||!File.Exists(o.Drawing)){MessageBox.Show("К этому заказу ещё не прикреплён чертёж.");return;}string ext=Path.GetExtension(o.Drawing).ToLowerInvariant();if(ext==".png"||ext==".jpg"||ext==".jpeg"){using(var image=Image.FromFile(o.Drawing)){using(var preview=new Form{Text="Чертёж · заказ №"+o.Id,StartPosition=FormStartPosition.CenterParent,Size=new Size(900,700),MinimumSize=new Size(500,400),BackColor=Color.FromArgb(244,247,243)}){var picture=new PictureBox{Dock=DockStyle.Fill,SizeMode=PictureBoxSizeMode.Zoom,Image=new Bitmap(image)};preview.Controls.Add(picture);preview.ShowDialog(this);}}}else{System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo{FileName=o.Drawing,UseShellExecute=true});}};list.SelectedIndexChanged+=delegate{if(list.SelectedIndex<0)return;var o=orders[list.SelectedIndex];info.Text="Заказ №"+o.Id+"\r\nСтатус: "+o.Status+"\r\nСоздан: "+o.Created.ToString("dd.MM.yyyy HH:mm")+"\r\n\r\nЗаказчик: "+o.Customer+"\r\nТелефон: "+o.Phone+"\r\nПроект: "+o.Project+"\r\nРазмер потолка: "+o.Width+" × "+o.Height+" м\r\nПлощадь: "+(o.Width*o.Height).ToString("0.00")+" м²\r\n\r\nКомментарий:\r\n"+o.Notes+"\r\n\r\nЧертёж: "+(string.IsNullOrEmpty(o.Drawing)?"не отправлен":o.Drawing);};reply.Click+=delegate{if(list.SelectedIndex<0){MessageBox.Show("Заказов пока нет.");return;}using(OpenFileDialog d=new OpenFileDialog{Filter="Чертёж и изображения|*.pdf;*.png;*.jpg;*.jpeg;*.dwg;*.dxf|Все файлы|*.*"})if(d.ShowDialog()!=DialogResult.OK)return;else{var o=orders[list.SelectedIndex];string source=d.FileName;string folder=Path.Combine(root,"drawings");Directory.CreateDirectory(folder);string dest=Path.Combine(folder,"order_"+o.Id+"_"+Path.GetFileName(source));File.Copy(source,dest,true);o.Drawing=dest;o.Status="Чертёж отправлен";Save();int idx=list.SelectedIndex;refresh();list.SelectedIndex=idx;MessageBox.Show("Чертёж прикреплён к заказу.");}};refresh();}
        Button Button(string t,bool primary){var b=new Button{Text=t,FlatStyle=FlatStyle.Flat,BackColor=primary?green:Color.White,ForeColor=primary?Color.White:forest,Font=new Font("Segoe UI",9,FontStyle.Bold),Cursor=Cursors.Hand};b.FlatAppearance.BorderColor=green;return b;}
        void LoadData(){try{string f=Path.Combine(root,"orders.xml");if(File.Exists(f)){using(var stream=File.OpenRead(f)){orders.AddRange((List<DemoOrder>)new System.Xml.Serialization.XmlSerializer(typeof(List<DemoOrder>)).Deserialize(stream));}}}catch{}}
        void Save(){using(var stream=File.Create(Path.Combine(root,"orders.xml"))){new System.Xml.Serialization.XmlSerializer(typeof(List<DemoOrder>)).Serialize(stream,orders);}}
    }
}

