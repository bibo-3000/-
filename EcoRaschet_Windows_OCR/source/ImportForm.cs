using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;

namespace EcoRaschetDesktop
{
    /// <summary>
    /// Диалог импорта замерного листа / чертежа: превью страницы, распознанные данные
    /// (заказчик, адрес, телефон, площадь, позиции замера), найденные размеры и поля для правки.
    /// Результат: DialogResult.OK + ApplyDimensions/AppliedWidth/AppliedHeight/Customer/Address/Phone/AreaValue/Items.
    /// </summary>
    public sealed class ImportForm : Form
    {
        private readonly string _filePath;
        private readonly decimal _currentWidth;
        private readonly decimal _currentHeight;
        private readonly decimal _currentArea;
        private readonly string _currentCustomer;
        private readonly string _currentAddress;
        private readonly string _currentPhone;

        private DocumentImporter _importer;
        private PageAnalysis _analysis;
        private int _pageIndex;
        private int _pageCount;
        private int _loadVersion;
        private bool _busy;
        private bool _closed;

        public bool ApplyDimensions;
        public decimal AppliedWidth;
        public decimal AppliedHeight;
        public decimal AreaValue;
        public string Customer = "";
        public string Address = "";
        public string Phone = "";
        public List<SheetItem> Items = new List<SheetItem>();

        private Label lblFile, lblPage, lblStatus, lblCandTitle, lblTextTitle, lblHint;
        private Label lblCust, lblAddr, lblPhone, lblArea, lblW, lblH, lblFormat, lblItemsTotal;
        private PictureBox preview;
        private Panel previewPanel, rightPanel, navPanel, buttonsPanel;
        private GroupBox sheetGroup, dimsGroup, itemsGroup;
        private ListBox lstCandidates;
        private TextBox txtText, txtCustomer, txtAddress, txtPhone, txtItems;
        private NumericUpDown numArea, numWidth, numHeight;
        private Button btnPrev, btnNext, btnApply, btnAttachOnly, btnCancel;

        private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");

        public ImportForm(string filePath, decimal currentWidth, decimal currentHeight,
            string currentCustomer = null, string currentAddress = null, string currentPhone = null, decimal currentArea = 0m)
        {
            _filePath = filePath;
            _currentWidth = currentWidth;
            _currentHeight = currentHeight;
            _currentArea = currentArea;
            _currentCustomer = currentCustomer ?? "";
            _currentAddress = currentAddress ?? "";
            _currentPhone = currentPhone ?? "";

            Color forest = Color.FromArgb(20, 49, 39);
            Color green = Color.FromArgb(23, 121, 91);
            Color pale = Color.FromArgb(244, 247, 243);

            Text = "Импорт замерного листа · " + Path.GetFileName(filePath);
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(1180, 860);
            MinimumSize = new Size(1040, 800);
            BackColor = pale;
            Font = new Font("Segoe UI", 9);
            ShowInTaskbar = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);

            // ----- Заголовок с переключателем страниц -----
            Panel head = new Panel { Dock = DockStyle.Top, Height = 56, BackColor = Color.White, Padding = new Padding(16, 0, 16, 0) };
            lblFile = new Label
            {
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft,
                Font = new Font("Segoe UI", 11, FontStyle.Bold),
                ForeColor = forest,
                AutoEllipsis = true,
                Text = "Файл: " + Path.GetFileName(filePath)
            };
            navPanel = new Panel { Dock = DockStyle.Right, Width = 232 };
            btnPrev = NavButton("◀");
            btnNext = NavButton("▶");
            lblPage = new Label { TextAlign = ContentAlignment.MiddleCenter, ForeColor = Color.DimGray };
            btnPrev.SetBounds(0, 10, 34, 32);
            btnNext.SetBounds(198, 10, 34, 32);
            lblPage.SetBounds(36, 10, 160, 32);
            btnPrev.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            btnNext.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            lblPage.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            navPanel.Controls.Add(lblPage);
            navPanel.Controls.Add(btnPrev);
            navPanel.Controls.Add(btnNext);
            head.Controls.Add(lblFile);
            head.Controls.Add(navPanel);

            // ----- Тело: превью слева, параметры справа -----
            Panel body = new Panel { Dock = DockStyle.Fill, Padding = new Padding(14, 12, 14, 12), BackColor = pale };
            TableLayoutPanel grid = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = pale };
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
            grid.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 440));
            grid.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

            previewPanel = new Panel { Dock = DockStyle.Fill, BackColor = Color.White, BorderStyle = BorderStyle.FixedSingle, Padding = new Padding(4), Margin = new Padding(0, 0, 12, 0) };
            preview = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(243, 245, 242) };
            previewPanel.Controls.Add(preview);
            grid.Controls.Add(previewPanel, 0, 0);

            rightPanel = new Panel { Dock = DockStyle.Fill, BackColor = pale, Margin = new Padding(0) };
            grid.Controls.Add(rightPanel, 1, 0);
            body.Controls.Add(grid);

            // ----- Правая колонка -----
            lblStatus = new Label
            {
                AutoSize = false,
                AutoEllipsis = true,
                Font = new Font("Segoe UI", 8.25f),
                ForeColor = Color.FromArgb(70, 85, 76),
                Text = "Открываю документ…"
            };

            // Данные замерного листа (заказчик, адрес, телефон)
            sheetGroup = Group("ДАННЫЕ ЗАМЕРНОГО ЛИСТА", green);
            lblCust = RowLabel("Заказчик");
            lblAddr = RowLabel("Адрес");
            lblPhone = RowLabel("Телефон");
            txtCustomer = FieldBox(_currentCustomer);
            txtAddress = FieldBox(_currentAddress);
            txtPhone = FieldBox(_currentPhone);
            sheetGroup.Controls.Add(lblCust);
            sheetGroup.Controls.Add(txtCustomer);
            sheetGroup.Controls.Add(lblAddr);
            sheetGroup.Controls.Add(txtAddress);
            sheetGroup.Controls.Add(lblPhone);
            sheetGroup.Controls.Add(txtPhone);

            // Параметры расчёта
            dimsGroup = Group("ПАРАМЕТРЫ РАСЧЁТА", green);
            lblArea = RowLabel("Площадь по замеру, м²");
            lblW = RowLabel("Ширина стены, м");
            lblH = RowLabel("Высота стены, м");
            numArea = NumField(_currentArea, 10000m);
            numWidth = NumField(_currentWidth, 100m);
            numHeight = NumField(_currentHeight, 100m);
            foreach (Label l in new Label[] { lblArea, lblW, lblH })
            {
                l.Font = new Font("Segoe UI", 8.5f);
                dimsGroup.Controls.Add(l);
            }
            dimsGroup.Controls.Add(numArea);
            dimsGroup.Controls.Add(numWidth);
            dimsGroup.Controls.Add(numHeight);

            // Позиции замера
            itemsGroup = Group("ПОЗИЦИИ ЗАМЕРА", green);
            txtItems = new TextBox
            {
                Multiline = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = false,
                Font = new Font("Consolas", 8.5f),
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };
            lblFormat = new Label
            {
                AutoSize = false,
                AutoEllipsis = true,
                Font = new Font("Segoe UI", 7.5f),
                ForeColor = Color.Gray,
                Text = "Строки: Название; Кол-во; Ед.; Цена за ед.  (Сумма = Кол-во × Цена)"
            };
            lblItemsTotal = new Label
            {
                AutoSize = false,
                AutoEllipsis = true,
                Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
                ForeColor = forest
            };
            itemsGroup.Controls.Add(txtItems);
            itemsGroup.Controls.Add(lblFormat);
            itemsGroup.Controls.Add(lblItemsTotal);

            lblCandTitle = new Label
            {
                AutoSize = false,
                Text = "Найденные размеры (нажмите, чтобы подставить):",
                Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
                ForeColor = green,
                TextAlign = ContentAlignment.MiddleLeft
            };
            lstCandidates = new ListBox
            {
                IntegralHeight = false,
                Font = new Font("Segoe UI", 8.25f),
                HorizontalScrollbar = true,
                SelectionMode = SelectionMode.One
            };
            lstCandidates.SelectedIndexChanged += CandidateChanged;

            lblTextTitle = new Label
            {
                AutoSize = false,
                Text = "Распознанный текст страницы:",
                Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
                ForeColor = Color.FromArgb(75, 90, 81),
                TextAlign = ContentAlignment.MiddleLeft
            };
            txtText = new TextBox
            {
                Multiline = true,
                ReadOnly = true,
                ScrollBars = ScrollBars.Both,
                WordWrap = true,
                Font = new Font("Consolas", 8.25f),
                BackColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };

            buttonsPanel = new Panel { BackColor = pale };
            btnApply = MakeButton("Применить и прикрепить", true);
            btnAttachOnly = MakeButton("Прикрепить без изменений", false);
            btnCancel = MakeButton("Отмена", false);
            btnApply.Click += ApplyClick;
            btnAttachOnly.Click += AttachOnlyClick;
            btnCancel.DialogResult = DialogResult.Cancel;
            buttonsPanel.Controls.Add(btnApply);
            buttonsPanel.Controls.Add(btnAttachOnly);
            buttonsPanel.Controls.Add(btnCancel);

            lblHint = new Label
            {
                AutoSize = false,
                Font = new Font("Segoe UI", 7.5f),
                ForeColor = Color.Gray,
                Text = "Проверьте распознанные данные: рукописный текст OCR может ошибаться. «Применить» перенесёт заказчика, адрес, телефон, площадь и позиции в расчёт. Файл копируется в папку данных приложения."
            };

            rightPanel.Controls.Add(lblStatus);
            rightPanel.Controls.Add(sheetGroup);
            rightPanel.Controls.Add(dimsGroup);
            rightPanel.Controls.Add(itemsGroup);
            rightPanel.Controls.Add(lblCandTitle);
            rightPanel.Controls.Add(lstCandidates);
            rightPanel.Controls.Add(lblTextTitle);
            rightPanel.Controls.Add(txtText);
            rightPanel.Controls.Add(buttonsPanel);
            rightPanel.Controls.Add(lblHint);
            rightPanel.Resize += delegate { LayoutRight(); };

            txtItems.TextChanged += delegate { RefreshItemsTotals(); };
            btnPrev.Click += PrevClick;
            btnNext.Click += NextClick;
            CancelButton = btnCancel;

            Controls.Add(body);
            Controls.Add(head);
            LayoutRight();
            RefreshItemsTotals();
            SetBusy(true, "Открываю документ…");

            Shown += async delegate { await OpenDocumentAsync(); };
            FormClosed += delegate
            {
                _closed = true;
                _loadVersion++;
                if (_analysis != null)
                {
                    preview.Image = null;
                    _analysis.Dispose();
                    _analysis = null;
                }
                if (_importer != null)
                {
                    _importer.Dispose();
                    _importer = null;
                }
            };
        }

        private static GroupBox Group(string text, Color green)
        {
            return new GroupBox
            {
                Text = text,
                Font = new Font("Segoe UI", 8.25f, FontStyle.Bold),
                ForeColor = green,
                BackColor = Color.White
            };
        }

        private static Label RowLabel(string text)
        {
            return new Label
            {
                Text = text,
                Font = new Font("Segoe UI", 8.5f),
                ForeColor = Color.FromArgb(75, 90, 81),
                AutoSize = false,
                TextAlign = ContentAlignment.MiddleLeft
            };
        }

        private static TextBox FieldBox(string value)
        {
            return new TextBox
            {
                Text = value ?? "",
                Font = new Font("Segoe UI", 9.5f),
                AutoSize = false,
                BorderStyle = BorderStyle.FixedSingle
            };
        }

        private static NumericUpDown NumField(decimal value, decimal max)
        {
            NumericUpDown n = new NumericUpDown
            {
                Minimum = 0m,
                Maximum = max,
                DecimalPlaces = 2,
                Increment = 0.1m,
                ThousandsSeparator = true,
                Width = 170,
                Font = new Font("Segoe UI", 9.5f)
            };
            n.Value = Clamp(value, n.Minimum, n.Maximum);
            return n;
        }

        private static decimal Clamp(decimal v, decimal min, decimal max)
        {
            if (v < min) return min;
            if (v > max) return max;
            return v;
        }

        private static Button NavButton(string text)
        {
            Button b = new Button
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White,
                ForeColor = Color.FromArgb(20, 49, 39),
                Font = new Font("Segoe UI", 9, FontStyle.Bold),
                Cursor = Cursors.Hand
            };
            b.FlatAppearance.BorderColor = Color.FromArgb(190, 205, 197);
            return b;
        }

        private static Button MakeButton(string text, bool primary)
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

        private static string Fmt(decimal v) { return v.ToString("0.##", Ru); }

        private static string Money(decimal v) { return string.Format(Ru, "{0:N0} ₽", v); }

        private static string ItemsToText(List<SheetItem> items)
        {
            StringBuilder sb = new StringBuilder();
            if (items == null) return "";
            foreach (SheetItem it in items)
                sb.AppendLine(it.Name + "; " + Fmt(it.Qty) + "; " + it.Unit + "; " + Fmt(it.Price));
            return sb.ToString().TrimEnd();
        }

        private static bool TryDec(string s, out decimal v)
        {
            v = 0m;
            if (s == null) return false;
            s = s.Replace("\u00A0", " ").Replace("\u202F", " ").Replace(" ", "").Replace("₽", "").Replace("руб.", "").Replace("руб", "").Replace(',', '.').Trim();
            if (s.Length == 0) return false;
            return decimal.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);
        }

        private static bool TryParseItems(string text, out List<SheetItem> list, out string error)
        {
            list = new List<SheetItem>();
            error = "";
            if (string.IsNullOrWhiteSpace(text)) return true;
            string[] lines = (text ?? "").Replace("\r", "\n").Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string s = lines[i].Trim();
                if (s.Length == 0) continue;
                string[] p = s.Split(new char[] { ';', '\t', '|' });
                if (p.Length < 2)
                {
                    error = "Строка " + (i + 1) + ": нужен формат «Название; Кол-во; Ед.; Цена за ед.». Пример: Карниз; 6; м; 2500";
                    return false;
                }
                string name = p[0].Trim();
                if (name.Length == 0)
                {
                    error = "Строка " + (i + 1) + ": не указано название.";
                    return false;
                }
                decimal qty, price = 0m;
                if (!TryDec(p[1], out qty) || qty < 0m)
                {
                    error = "Строка " + (i + 1) + ": неверное количество «" + p[1].Trim() + "».";
                    return false;
                }
                string unit = p.Length > 2 ? p[2].Trim() : "";
                if (unit.Length == 0) unit = "шт";
                if (p.Length >= 4)
                {
                    if (p[3].Trim().Length > 0 && (!TryDec(p[3], out price) || price < 0m))
                    {
                        error = "Строка " + (i + 1) + ": неверная цена «" + p[3].Trim() + "».";
                        return false;
                    }
                }
                else if (p.Length == 3)
                {
                    decimal maybePrice;
                    if (TryDec(p[2], out maybePrice) && maybePrice >= 0m && HasNoLetters(p[2]))
                    {
                        price = maybePrice;
                        unit = "шт";
                    }
                }
                list.Add(new SheetItem(name, unit, qty, price));
            }
            return true;
        }

        private static bool HasNoLetters(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            foreach (char c in s) if (char.IsLetter(c)) return false;
            return true;
        }

        private void RefreshItemsTotals()
        {
            List<SheetItem> list;
            string err;
            if (TryParseItems(txtItems.Text, out list, out err))
            {
                if (list.Count == 0)
                {
                    lblItemsTotal.Text = "Позиции не распознаны — можно добавить вручную или оставить пустым.";
                    lblItemsTotal.ForeColor = Color.FromArgb(150, 90, 20);
                }
                else
                {
                    decimal sum = 0m;
                    foreach (SheetItem it in list) sum += it.Sum;
                    lblItemsTotal.Text = "Сумма позиций: " + Money(sum) + " · строк: " + list.Count;
                    lblItemsTotal.ForeColor = Color.FromArgb(20, 49, 39);
                }
            }
            else
            {
                lblItemsTotal.Text = "Проверьте список: " + err;
                lblItemsTotal.ForeColor = Color.FromArgb(170, 60, 40);
            }
        }

        private void LoadSheetFields(SheetData sheet)
        {
            if (sheet == null) sheet = new SheetData();
            txtCustomer.Text = sheet.Customer.Length > 0 ? sheet.Customer : _currentCustomer;
            txtAddress.Text = sheet.Address.Length > 0 ? sheet.Address : _currentAddress;
            txtPhone.Text = sheet.Phone.Length > 0 ? sheet.Phone : _currentPhone;
            decimal area = sheet.Area.HasValue ? sheet.Area.Value : _currentArea;
            numArea.Value = Clamp(area, numArea.Minimum, numArea.Maximum);
            txtItems.Text = ItemsToText(sheet.Items);
            RefreshItemsTotals();
        }

        private void LayoutRight()
        {
            int rw = rightPanel.ClientSize.Width;
            int rh = rightPanel.ClientSize.Height;
            if (rw <= 0 || rh <= 0)
                return;

            lblStatus.SetBounds(0, 0, rw, 44);

            sheetGroup.SetBounds(0, 46, rw, 108);
            lblCust.SetBounds(10, 22, 80, 24);
            txtCustomer.SetBounds(94, 21, rw - 104, 25);
            lblAddr.SetBounds(10, 48, 80, 24);
            txtAddress.SetBounds(94, 47, rw - 104, 25);
            lblPhone.SetBounds(10, 74, 80, 24);
            txtPhone.SetBounds(94, 73, rw - 104, 25);

            dimsGroup.SetBounds(0, 158, rw, 112);
            lblArea.SetBounds(12, 22, 175, 24);
            numArea.SetBounds(192, 19, rw - 206, 26);
            lblW.SetBounds(12, 50, 175, 24);
            numWidth.SetBounds(192, 47, rw - 206, 26);
            lblH.SetBounds(12, 78, 175, 24);
            numHeight.SetBounds(192, 75, rw - 206, 26);

            itemsGroup.SetBounds(0, 274, rw, 124);
            txtItems.SetBounds(10, 20, rw - 20, 60);
            lblFormat.SetBounds(10, 82, rw - 20, 14);
            lblItemsTotal.SetBounds(10, 99, rw - 20, 18);

            lblCandTitle.SetBounds(0, 402, rw, 16);
            lstCandidates.SetBounds(0, 420, rw, 52);
            lblTextTitle.SetBounds(0, 476, rw, 16);

            const int hintH = 42;
            const int buttonsH = 72;
            const int gap = 6;

            int hintY = rh - hintH;
            lblHint.SetBounds(0, hintY, rw, hintH);

            int buttonsY = hintY - gap - buttonsH;
            buttonsPanel.SetBounds(0, buttonsY, rw, buttonsH);
            btnApply.SetBounds(0, 0, rw, 32);
            int half = (rw - 8) / 2;
            btnAttachOnly.SetBounds(0, 40, half, 30);
            btnCancel.SetBounds(half + 8, 40, rw - half - 8, 30);

            int textY = 494;
            int textH = Math.Max(30, buttonsY - gap - textY);
            txtText.SetBounds(0, textY, rw, textH);
        }

        private void SetBusy(bool busy, string message)
        {
            _busy = busy;
            bool ready = !busy && _importer != null && _analysis != null;
            btnApply.Enabled = ready;
            btnAttachOnly.Enabled = !busy && _importer != null;
            btnPrev.Enabled = !busy && _pageIndex > 0;
            btnNext.Enabled = !busy && _pageIndex < _pageCount - 1;
            lstCandidates.Enabled = !busy;
            Cursor = busy ? Cursors.WaitCursor : Cursors.Default;
            if (message != null)
            {
                lblStatus.ForeColor = Color.FromArgb(70, 85, 76);
                lblStatus.Text = message;
            }
        }

        private void ShowFatal(string message)
        {
            _busy = false;
            btnApply.Enabled = false;
            btnAttachOnly.Enabled = false;
            btnPrev.Enabled = false;
            btnNext.Enabled = false;
            lstCandidates.Enabled = false;
            Cursor = Cursors.Default;
            lblStatus.ForeColor = Color.FromArgb(170, 60, 40);
            lblStatus.Text = message;
        }

        private async Task OpenDocumentAsync()
        {
            string password = null;
            while (true)
            {
                SetBusy(true, "Открываю документ…");
                try
                {
                    DocumentImporter importer = await DocumentImporter.OpenAsync(_filePath, password);
                    if (_closed)
                    {
                        importer.Dispose();
                        return;
                    }
                    if (_importer != null)
                        _importer.Dispose();
                    _importer = importer;
                    break;
                }
                catch (PdfPasswordRequiredException)
                {
                    if (_closed)
                        return;
                    string prompt = password == null
                        ? "PDF защищён паролем. Введите пароль:"
                        : "Неверный пароль. Попробуйте ещё раз:";
                    using (PasswordDialog dlg = new PasswordDialog(Path.GetFileName(_filePath), prompt))
                    {
                        if (dlg.ShowDialog(this) != DialogResult.OK)
                        {
                            DialogResult = DialogResult.Cancel;
                            Close();
                            return;
                        }
                        password = dlg.Password;
                    }
                }
                catch (Exception ex)
                {
                    if (!_closed)
                        ShowFatal(ex.Message);
                    return;
                }
            }

            _pageCount = _importer.PageCount;
            _pageIndex = 0;
            lblFile.Text = "Файл: " + Path.GetFileName(_filePath) +
                (_importer.IsPdf ? "  ·  страниц: " + _pageCount : "  ·  изображение");
            await LoadPageAsync(0);
        }

        private async Task LoadPageAsync(int index)
        {
            if (_importer == null || _closed)
                return;
            int version = ++_loadVersion;
            string msg = AppSettings.OcrConfigured && !_importer.IsPdf
                ? "Распознаю замерный лист через Яндекс Vision OCR…"
                : "Анализирую страницу " + (index + 1) + (_pageCount > 1 ? " из " + _pageCount : "") +
                  "…  Извлечение текста и OCR могут занять несколько секунд.";
            SetBusy(true, msg);
            try
            {
                PageAnalysis analysis = await _importer.AnalyzePageAsync(index);
                if (_closed || version != _loadVersion)
                {
                    analysis.Dispose();
                    return;
                }
                ShowAnalysis(analysis);
            }
            catch (Exception ex)
            {
                if (_closed || version != _loadVersion)
                    return;
                ShowFatal("Не удалось обработать страницу: " + ex.Message);
            }
        }

        private void ShowAnalysis(PageAnalysis analysis)
        {
            if (_analysis != null)
            {
                preview.Image = null;
                _analysis.Dispose();
            }
            _analysis = analysis;
            preview.Image = analysis.Preview;

            lblStatus.ForeColor = Color.FromArgb(70, 85, 76);
            lblStatus.Text = analysis.Status;

            string text = (analysis.Text ?? "").Replace("\r\n", "\n").Replace("\r", "\n").Replace("\n", "\r\n");
            if (text.Length > 30000)
                text = text.Substring(0, 30000) + "\r\n…";
            txtText.Text = text;

            LoadSheetFields(analysis.Sheet);

            lstCandidates.BeginUpdate();
            lstCandidates.Items.Clear();
            foreach (DimensionCandidate c in analysis.Candidates)
                lstCandidates.Items.Add(c);
            lstCandidates.EndUpdate();
            lstCandidates.TopIndex = 0;

            lblPage.Text = _pageCount > 1
                ? "Страница " + (_pageIndex + 1) + " из " + _pageCount
                : (_importer != null && _importer.IsPdf ? "Страниц: 1" : "");
            lblPage.Visible = _pageCount > 1;
            btnPrev.Visible = _pageCount > 1;
            btnNext.Visible = _pageCount > 1;

            SetBusy(false, null);

            // Первый (наиболее вероятный) вариант сразу подставляем в поля,
            // чтобы выделенный в списке вариант совпадал со значениями к применению.
            if (lstCandidates.Items.Count > 0)
            {
                lstCandidates.SelectedIndex = 0;
                ApplySelectedCandidate();
            }
        }

        private async void PrevClick(object sender, EventArgs e)
        {
            if (_busy || _pageIndex <= 0)
                return;
            _pageIndex--;
            await LoadPageAsync(_pageIndex);
        }

        private async void NextClick(object sender, EventArgs e)
        {
            if (_busy || _pageIndex >= _pageCount - 1)
                return;
            _pageIndex++;
            await LoadPageAsync(_pageIndex);
        }

        private void CandidateChanged(object sender, EventArgs e)
        {
            if (_busy)
                return;
            ApplySelectedCandidate();
        }

        private void ApplySelectedCandidate()
        {
            DimensionCandidate c = lstCandidates.SelectedItem as DimensionCandidate;
            if (c == null)
                return;
            if (c.Width.HasValue)
                numWidth.Value = Clamp(c.Width.Value, numWidth.Minimum, numWidth.Maximum);
            if (c.Height.HasValue)
                numHeight.Value = Clamp(c.Height.Value, numHeight.Minimum, numHeight.Maximum);
        }

        private void ApplyClick(object sender, EventArgs e)
        {
            if (_busy || _importer == null || _analysis == null)
                return;
            if (numWidth.Value <= 0m || numHeight.Value <= 0m)
            {
                MessageBox.Show(this,
                    "Ширина и высота должны быть больше нуля. Укажите размеры или нажмите «Прикрепить без изменений».",
                    "ЭкоРасчёт", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            List<SheetItem> parsed;
            string err;
            if (!TryParseItems(txtItems.Text, out parsed, out err))
            {
                MessageBox.Show(this, err, "Проверьте список позиций", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                txtItems.Focus();
                return;
            }
            Customer = txtCustomer.Text.Trim();
            Address = txtAddress.Text.Trim();
            Phone = txtPhone.Text.Trim();
            AreaValue = numArea.Value;
            Items = parsed;
            ApplyDimensions = true;
            AppliedWidth = numWidth.Value;
            AppliedHeight = numHeight.Value;
            DialogResult = DialogResult.OK;
        }

        private void AttachOnlyClick(object sender, EventArgs e)
        {
            if (_busy || _importer == null || _analysis == null)
                return;
            ApplyDimensions = false;
            Items = new List<SheetItem>();
            DialogResult = DialogResult.OK;
        }
    }

    /// <summary>Небольшой диалог запроса пароля к PDF.</summary>
    public sealed class PasswordDialog : Form
    {
        private readonly TextBox _box;

        public string Password { get { return _box.Text; } }

        public PasswordDialog(string fileName, string prompt)
        {
            Text = "PDF защищён паролем";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterParent;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ClientSize = new Size(420, 150);
            Font = new Font("Segoe UI", 9.5f);
            BackColor = Color.White;

            Label label = new Label
            {
                Text = prompt + "\r\n" + fileName,
                AutoSize = false,
                Location = new Point(16, 12),
                Size = new Size(388, 48),
                AutoEllipsis = true
            };
            _box = new TextBox
            {
                UseSystemPasswordChar = true,
                Location = new Point(16, 66),
                Width = 388,
                Font = new Font("Segoe UI", 10)
            };
            Button ok = new Button
            {
                Text = "Открыть",
                Location = new Point(196, 108),
                Size = new Size(110, 30),
                DialogResult = DialogResult.OK,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(23, 121, 91),
                ForeColor = Color.White,
                Font = new Font("Segoe UI", 9, FontStyle.Bold)
            };
            Button cancel = new Button
            {
                Text = "Отмена",
                Location = new Point(312, 108),
                Size = new Size(100, 30),
                DialogResult = DialogResult.Cancel,
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.White
            };
            Controls.Add(label);
            Controls.Add(_box);
            Controls.Add(ok);
            Controls.Add(cancel);
            AcceptButton = ok;
            CancelButton = cancel;
            Shown += delegate { _box.Focus(); };
        }
    }
}
