using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using UglyToad.PdfPig;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using Windows.Storage;
using Windows.Storage.Streams;
using WinPdfDocument = Windows.Data.Pdf.PdfDocument;
using PigPdfDocument = UglyToad.PdfPig.PdfDocument;

namespace EcoRaschetDesktop
{
    /// <summary>PDF защищён паролем (или введён неверный пароль).</summary>
    public sealed class PdfPasswordRequiredException : Exception
    {
        public PdfPasswordRequiredException(string message) : base(message) { }
    }

    /// <summary>Файл нельзя открыть как документ (нет файла, повреждён, неподдерживаемый формат).</summary>
    public sealed class ImportFileException : Exception
    {
        public ImportFileException(string message) : base(message) { }
    }

    /// <summary>Найденный в документе вариант размеров стены (метры).</summary>
    public sealed class DimensionCandidate
    {
        public decimal? Width;
        public decimal? Height;
        public string Label;
        public string Source;
        public int Score;

        public override string ToString()
        {
            string src = Source ?? "";
            if (src.Length > 46)
                src = src.Substring(0, 45) + "…";
            return Label + "   ·   " + src;
        }
    }

    /// <summary>Результат анализа одной страницы: превью, распознанный текст и найденные размеры.</summary>
    public sealed class PageAnalysis : IDisposable
    {
        public Bitmap Preview;
        public string Text = "";
        public string TextSource = "";
        public string Status = "";
        public List<DimensionCandidate> Candidates = new List<DimensionCandidate>();
        /// <summary>Данные замерного листа (заказчик, адрес, телефон, площадь, позиции).</summary>
        public SheetData Sheet = new SheetData();

        public void Dispose()
        {
            if (Preview != null)
            {
                Preview.Dispose();
                Preview = null;
            }
        }
    }

    /// <summary>
    /// Открывает PDF (через встроенный в Windows движок Windows.Data.Pdf) и изображения,
    /// рендерит страницу в превью, извлекает текстовый слой (PdfPig),
    /// а для сканов без текстового слоя выполняет OCR (Windows.Media.Ocr).
    /// </summary>
    public sealed class DocumentImporter : IDisposable
    {
        public const long MaxFileBytes = 100L * 1024 * 1024;
        private const uint RenderWidth = 2000;
        private const int MaxImageSide = 2600;
        private const int WrongPasswordHResult = unchecked((int)0x8007052B);

        private readonly string _path;
        private readonly bool _isPdf;
        private WinPdfDocument _pdf;
        private PigPdfDocument _pig;
        private bool _pigTried;
        private string _password;
        private OcrEngine _ocr;
        private bool _ocrTried;
        private string _ocrLanguage = "";
        private readonly Dictionary<int, string> _textCache = new Dictionary<int, string>();

        public int PageCount { get; private set; }
        public bool IsPdf { get { return _isPdf; } }

        private DocumentImporter(string path, bool isPdf)
        {
            _path = path;
            _isPdf = isPdf;
            PageCount = isPdf ? 0 : 1;
        }

        public static async Task<DocumentImporter> OpenAsync(string path, string password = null)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
                throw new ImportFileException("Файл не найден.");
            FileInfo info = new FileInfo(path);
            if (info.Length == 0)
                throw new ImportFileException("Файл пустой.");
            if (info.Length > MaxFileBytes)
                throw new ImportFileException("Файл слишком большой (более 100 МБ).");

            string ext = (info.Extension ?? "").ToLowerInvariant();
            bool isPdf = ext == ".pdf";
            bool isImage = ext == ".jpg" || ext == ".jpeg" || ext == ".png" || ext == ".bmp" || ext == ".gif" || ext == ".tif" || ext == ".tiff";
            if (!isPdf && !isImage)
                throw new ImportFileException("Поддерживаются PDF, JPG, PNG, BMP, GIF и TIFF.");

            DocumentImporter importer = new DocumentImporter(path, isPdf);
            try
            {
                if (isPdf)
                    await importer.LoadPdfAsync(password);
                else
                    importer.ValidateImage();
                return importer;
            }
            catch
            {
                importer.Dispose();
                throw;
            }
        }

        private async Task LoadPdfAsync(string password)
        {
            try
            {
                StorageFile file = await StorageFile.GetFileFromPathAsync(Path.GetFullPath(_path));
                WinPdfDocument doc = string.IsNullOrEmpty(password)
                    ? await WinPdfDocument.LoadFromFileAsync(file)
                    : await WinPdfDocument.LoadFromFileAsync(file, password);

                if (doc == null || doc.PageCount == 0)
                    throw new ImportFileException("В PDF нет страниц.");

                _pdf = doc;
                _password = password;
                PageCount = (int)doc.PageCount;
            }
            catch (ImportFileException)
            {
                throw;
            }
            catch (Exception ex)
            {
                if (ex.HResult == WrongPasswordHResult)
                {
                    throw new PdfPasswordRequiredException(string.IsNullOrEmpty(password)
                        ? "PDF защищён паролем."
                        : "Неверный пароль.");
                }
                throw new ImportFileException("Не удалось открыть PDF: файл повреждён или не является PDF-документом.");
            }
        }

        private void ValidateImage()
        {
            try
            {
                using (FileStream fs = new FileStream(_path, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (Image img = Image.FromStream(fs, false, true))
                {
                    if (img.Width <= 0 || img.Height <= 0)
                        throw new ImportFileException("Не удалось открыть изображение: файл повреждён.");
                }
            }
            catch (ImportFileException)
            {
                throw;
            }
            catch (Exception)
            {
                throw new ImportFileException("Не удалось открыть изображение: файл повреждён или формат не поддерживается.");
            }
        }

        public async Task<PageAnalysis> AnalyzePageAsync(int pageIndex)
        {
            if (pageIndex < 0 || pageIndex >= PageCount)
                throw new ArgumentOutOfRangeException("pageIndex");

            PageAnalysis result = new PageAnalysis();
            try
            {
                Bitmap preview;
                if (_isPdf)
                {
                    preview = await RenderPdfPageAsync(pageIndex);
                }
                else
                {
                    using (Bitmap raw = await Task.Run(() => LoadImageRaw(_path)))
                    {
                        preview = ScaleDown(raw, MaxImageSide);
                    }
                }
                result.Preview = preview;

                string textLayer = "";
                if (_isPdf)
                    textLayer = (await Task.Run(() => GetPdfTextLayer(pageIndex)) ?? "").Trim();

                bool hasTextLayer = CountMeaningfulChars(textLayer) >= 12;
                string ocrText = null;
                string ocrProblem = null;
                string ocrSource = null;
                string ocrWarning = "";
                OcrPage ocrPage = null;
                SheetData sheet = new SheetData();

                if (!hasTextLayer)
                {
                    // 1. Облачный Яндекс Vision OCR (рукописный текст) — если ключ и Folder ID заданы в «Настройках».
                    if (AppSettings.OcrConfigured)
                    {
                        try
                        {
                            string model = AppSettings.YandexModel;
                            OcrPageResult yr;
                            if (_isPdf)
                            {
                                byte[] jpg = YandexOcr.EncodeJpeg(preview, 90L);
                                yr = YandexOcr.RecognizeBytes(jpg, "image/jpeg", AppSettings.YandexKey, AppSettings.YandexFolder, model);
                            }
                            else
                            {
                                yr = YandexOcr.RecognizeFile(_path);
                            }
                            if (yr.Page != null && !string.IsNullOrWhiteSpace(yr.Page.Text))
                            {
                                ocrPage = yr.Page;
                                ocrText = yr.Page.Text.Trim();
                                ocrSource = "Яндекс Vision OCR (" + (model == "page" ? "печатный" : "рукописный") + ")";
                            }
                            else
                            {
                                ocrWarning = "Яндекс Vision OCR: " + (yr.Error.Length > 0 ? yr.Error : "пустой ответ") + ". ";
                            }
                        }
                        catch (Exception ex)
                        {
                            ocrWarning = "Яндекс Vision OCR: " + ex.Message + ". ";
                        }
                    }

                    // 2. Локальный OCR Windows — если Яндекс не настроен или не сработал.
                    if (string.IsNullOrEmpty(ocrText))
                    {
                        EnsureOcr();
                        if (_ocr == null)
                        {
                            ocrProblem = "Распознавание текста (OCR) недоступно в Windows: не установлен компонент распознавания русского языка.";
                        }
                        else
                        {
                            try
                            {
                                OcrPage localPage = await RecognizePageAsync(preview, _ocr);
                                if (localPage != null && !string.IsNullOrWhiteSpace(localPage.Text))
                                {
                                    ocrPage = localPage;
                                    ocrText = localPage.Text.Trim();
                                    ocrSource = "OCR Windows" + (_ocrLanguage.Length > 0 ? " (" + _ocrLanguage + ")" : "");
                                    if (ocrWarning.Length > 0) ocrWarning += "Использован локальный OCR Windows. ";
                                }
                            }
                            catch (Exception)
                            {
                                ocrProblem = "Не удалось распознать текст на странице (ошибка OCR).";
                            }
                        }
                    }

                    if (!string.IsNullOrEmpty(ocrText))
                    {
                        if (ocrPage != null) sheet = SheetParser.Parse(ocrPage);
                        else sheet = SheetParser.ParsePlain(ocrText);
                    }
                }

                string text;
                string source;
                if (hasTextLayer)
                {
                    text = textLayer;
                    source = "текстовый слой PDF";
                    sheet = SheetParser.ParsePlain(textLayer);
                }
                else if (!string.IsNullOrEmpty(ocrText))
                {
                    text = ocrText;
                    source = ocrSource ?? ("OCR" + (_ocrLanguage.Length > 0 ? " (" + _ocrLanguage + ")" : ""));
                }
                else
                {
                    text = textLayer;
                    source = "";
                }

                List<DimensionCandidate> candidates = DimensionParser.Parse(text);

                // Если текстовый слой есть, но ни размеров, ни данных замера в нём не нашлось — пробуем OCR и объединяем результат.
                if ((candidates.Count == 0 || !sheet.HasClientData) && hasTextLayer)
                {
                    EnsureOcr();
                    if (_ocr != null)
                    {
                        try
                        {
                            OcrPage extraPage = await RecognizePageAsync(preview, _ocr);
                            string extra = extraPage != null ? (extraPage.Text ?? "").Trim() : "";
                            if (extra.Length > 0)
                            {
                                List<DimensionCandidate> extraCandidates = DimensionParser.Parse(extra);
                                bool changed = false;
                                if (candidates.Count == 0 && extraCandidates.Count > 0)
                                {
                                    candidates = extraCandidates;
                                    changed = true;
                                }
                                if (!sheet.HasClientData)
                                {
                                    SheetData extraSheet = SheetParser.Parse(extraPage);
                                    if (extraSheet.HasClientData)
                                    {
                                        sheet = extraSheet;
                                        changed = true;
                                    }
                                }
                                if (changed)
                                {
                                    text = textLayer + " " + extra;
                                    source = "текстовый слой PDF + OCR" + (_ocrLanguage.Length > 0 ? " (" + _ocrLanguage + ")" : "");
                                }
                            }
                        }
                        catch (Exception) { }
                    }
                }

                result.Text = text;
                result.TextSource = source;
                result.Candidates = candidates;
                result.Sheet = sheet;

                string sheetInfo = "";
                if (sheet.Area != null)
                    sheetInfo += " площадь по замеру " + sheet.Area.Value.ToString("0.##", CultureInfo.InvariantCulture) + " м²;";
                if (sheet.Items.Count > 0)
                    sheetInfo += " позиций замера: " + sheet.Items.Count + ";";
                if (sheet.Customer.Length > 0 || sheet.Address.Length > 0 || sheet.Phone.Length > 0)
                    sheetInfo += " данные клиента;";

                if (source.Length == 0)
                {
                    result.Status = ocrWarning + "Текст на странице не распознан. " +
                        (ocrProblem ?? "Введите данные и размеры вручную по чертежу.") +
                        " Это не мешает прикрепить файл.";
                }
                else
                {
                    string found;
                    if (candidates.Count > 0)
                        found = "Найдено вариантов размеров: " + candidates.Count + ". Проверьте и выберите подходящий.";
                    else if (sheetInfo.Length > 0)
                        found = "Данные замерного листа распознаны — проверьте поля справа.";
                    else
                        found = "Размеры и данные замера в тексте не найдены — введите ширину и высоту вручную по чертежу.";
                    result.Status = ocrWarning + "Источник: " + source + "." + (sheetInfo.Length > 0 ? " Замер:" + sheetInfo : "") + " " + found;
                }
                return result;
            }
            catch
            {
                result.Dispose();
                throw;
            }
        }

        private async Task<Bitmap> RenderPdfPageAsync(int pageIndex)
        {
            using (PdfPage page = _pdf.GetPage((uint)pageIndex))
            using (InMemoryRandomAccessStream stream = new InMemoryRandomAccessStream())
            {
                uint width = RenderWidth;
                Windows.Foundation.Size size = page.Size;
                if (size.Width > 0 && size.Height > 0)
                {
                    double scale = width / size.Width;
                    double height = size.Height * scale;
                    if (height > MaxImageSide)
                        width = (uint)Math.Max(400, Math.Round(width * MaxImageSide / height));
                }

                PdfPageRenderOptions options = new PdfPageRenderOptions { DestinationWidth = width };
                await page.RenderToStreamAsync(stream, options);
                stream.Seek(0);

                using (MemoryStream ms = new MemoryStream())
                {
                    await stream.AsStreamForRead().CopyToAsync(ms);
                    ms.Position = 0;
                    using (Bitmap tmp = new Bitmap(ms))
                    {
                        return new Bitmap(tmp);
                    }
                }
            }
        }

        private static Bitmap LoadImageRaw(string path)
        {
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (Image img = Image.FromStream(fs, false, true))
                {
                    return new Bitmap(img);
                }
            }
            catch (Exception)
            {
                throw new ImportFileException("Не удалось открыть изображение: файл повреждён или формат не поддерживается.");
            }
        }

        private static Bitmap ScaleDown(Bitmap source, int maxSide)
        {
            int w = source.Width, h = source.Height;
            if (w <= maxSide && h <= maxSide)
                return new Bitmap(source);

            double k = Math.Min((double)maxSide / w, (double)maxSide / h);
            int nw = Math.Max(1, (int)Math.Round(w * k));
            int nh = Math.Max(1, (int)Math.Round(h * k));
            Bitmap dest = new Bitmap(nw, nh, PixelFormat.Format32bppPArgb);
            using (Graphics g = Graphics.FromImage(dest))
            {
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.DrawImage(source, 0, 0, nw, nh);
            }
            return dest;
        }

        private string GetPdfTextLayer(int pageIndex)
        {
            string cached;
            if (_textCache.TryGetValue(pageIndex, out cached))
                return cached;

            if (!_pigTried)
            {
                _pigTried = true;
                try
                {
                    if (string.IsNullOrEmpty(_password))
                    {
                        _pig = PigPdfDocument.Open(_path);
                    }
                    else
                    {
                        _pig = PigPdfDocument.Open(_path, new ParsingOptions { Password = _password });
                    }
                }
                catch (Exception)
                {
                    _pig = null;
                }
            }

            string text = "";
            if (_pig != null)
            {
                try
                {
                    if (pageIndex + 1 <= _pig.NumberOfPages)
                    {
                        UglyToad.PdfPig.Content.Page page = _pig.GetPage(pageIndex + 1);
                        text = page.Text ?? "";
                    }
                }
                catch (Exception)
                {
                    text = "";
                }
            }
            _textCache[pageIndex] = text;
            return text;
        }

        private void EnsureOcr()
        {
            if (_ocrTried)
                return;
            _ocrTried = true;
            try
            {
                Windows.Globalization.Language ru = new Windows.Globalization.Language("ru");
                _ocr = OcrEngine.TryCreateFromLanguage(ru);
                if (_ocr == null)
                    _ocr = OcrEngine.TryCreateFromUserProfileLanguages();
                if (_ocr != null)
                    _ocrLanguage = _ocr.RecognizerLanguage.LanguageTag;
            }
            catch (Exception)
            {
                _ocr = null;
            }
        }

        private static async Task<OcrPage> RecognizePageAsync(Bitmap bitmap, OcrEngine engine)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                bitmap.Save(ms, ImageFormat.Png);
                ms.Position = 0;
                using (IRandomAccessStream ras = ms.AsRandomAccessStream())
                {
                    BitmapDecoder decoder = await BitmapDecoder.CreateAsync(ras);
                    using (SoftwareBitmap software = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied))
                    {
                        OcrResult result = await engine.RecognizeAsync(software);
                        OcrPage page = new OcrPage();
                        page.Width = bitmap.Width;
                        page.Height = bitmap.Height;
                        StringBuilder all = new StringBuilder();
                        foreach (Windows.Media.Ocr.OcrLine winLine in result.Lines)
                        {
                            OcrLine line = new OcrLine();
                            line.Text = winLine.Text ?? "";
                            foreach (Windows.Media.Ocr.OcrWord ww in winLine.Words)
                            {
                                OcrWord w = new OcrWord();
                                w.Text = ww.Text ?? "";
                                Windows.Foundation.Rect r = ww.BoundingRect;
                                w.X1 = r.X;
                                w.Y1 = r.Y;
                                w.X2 = r.X + r.Width;
                                w.Y2 = r.Y + r.Height;
                                line.Words.Add(w);
                            }
                            if (line.Words.Count > 0)
                            {
                                page.Lines.Add(line);
                                if (all.Length > 0) all.Append('\n');
                                all.Append(line.Text);
                            }
                        }
                        string full = (result.Text ?? "").Trim();
                        page.Text = full.Length > 0 ? full : all.ToString();
                        return page;
                    }
                }
            }
        }

        private static int CountMeaningfulChars(string s)
        {
            if (string.IsNullOrEmpty(s))
                return 0;
            int n = 0;
            foreach (char c in s)
            {
                if (char.IsLetterOrDigit(c))
                    n++;
            }
            return n;
        }

        public void Dispose()
        {
            try { if (_pig != null) _pig.Dispose(); } catch (Exception) { }
            _pig = null;
            _pdf = null;
            _ocr = null;
        }
    }

    /// <summary>Поиск размеров стены в тексте чертежа (текстовый слой PDF или результат OCR).</summary>
    public static class DimensionParser
    {
        private const string Num = @"(\d{1,5}(?:[.,]\d{1,3})?)";
        private const string Unit = @"(мм|см|м|mm|cm|m)";
        private static readonly RegexOptions Opt = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;

        private const string Filler = @"(?:\s+(?:стены|стен|помещения|комнаты|проема|проёма|потолка|полотна|гостиной|спальни|кухни|зала|офиса|квартиры|стенки)){0,2}";
        private const string PreUnit = @"\s*(?:,?\s*\(?\s*(?:мм|см|м|mm|cm|m)?\s*\)?\s*)?";

        // "Ширина стены: 5,2 м", "шириной 5.2m", "Width 5.2 m", "Ширина, м: 5,2"
        private static readonly Regex WidthLabel = new Regex(
            @"(?:ширин[а-яё]*|width)" + Filler + PreUnit + @"[:=№\-–—]?\s*" + Num + @"\s*" + Unit + "?",
            Opt);

        // "Высота стены: 2,8 м", "Height = 2.8 m", "Высота, м: 2,8"
        private static readonly Regex HeightLabel = new Regex(
            @"(?:высот[а-яё]*|height)" + Filler + PreUnit + @"[:=№\-–—]?\s*" + Num + @"\s*" + Unit + "?",
            Opt);

        // Короткие обозначения на чертежах: "Ш=5,2", "В:2,8", "W=5.2", "H=2.8"
        private static readonly Regex WidthShort = new Regex(
            @"(?:^|[\s(])[ШW]\s*[:=]\s*" + Num + @"\s*" + Unit + "?", Opt);
        private static readonly Regex HeightShort = new Regex(
            @"(?:^|[\s(])[ВBH]\s*[:=]\s*" + Num + @"\s*" + Unit + "?", Opt);

        // Пары вида "5,2 × 2,8 м", "5200x2800 мм", "5.2m x 2.8m"
        private static readonly Regex Pair = new Regex(
            @"(?<![\d.,])" + Num + @"\s*" + Unit + @"?\s*[xх×*]\s*" + Num + @"\s*" + Unit + @"?(?![\d.,])", Opt);

        // "Площадь стены 14,56 м²", "S = 14.56 m2"
        private static readonly Regex AreaLabel = new Regex(
            @"площад[а-яё]*" + Filler + @"\s*[:=]?\s*" + Num + @"\s*(?:м²|м2|m²|m2|кв\.?\s*м|sq\.?\s*m)",
            Opt);
        private static readonly Regex AreaShort = new Regex(
            @"(?:^|[\s(])S\s*[:=]\s*" + Num + @"\s*(?:м²|м2|m²|m2|кв\.?\s*м|sq\.?\s*m)", Opt);

        private sealed class Hit
        {
            public string Number;
            public string Unit;
            public int Index;
            public int Length;
        }

        public static List<DimensionCandidate> Parse(string rawText)
        {
            List<DimensionCandidate> all = new List<DimensionCandidate>();
            if (string.IsNullOrWhiteSpace(rawText))
                return all;

            string text = Normalize(rawText);
            if (text.Length == 0)
                return all;

            List<Hit> widthHits = MatchLabels(text, WidthLabel, WidthShort);
            List<Hit> heightHits = MatchLabels(text, HeightLabel, HeightShort);
            List<Hit> areaHits = MatchLabels(text, AreaLabel, AreaShort);

            // 1. Готовые пары "ширина × высота".
            foreach (Match m in Pair.Matches(text))
            {
                string n1 = m.Groups[1].Value, n2 = m.Groups[3].Value;
                string u1 = m.Groups[2].Success ? m.Groups[2].Value : null;
                string u2 = m.Groups[4].Success ? m.Groups[4].Value : null;
                bool explicitUnit = u1 != null || u2 != null;
                string shared1 = u1 ?? u2;
                string shared2 = u2 ?? u1;

                List<decimal> widths = Interpret(n1, u1, shared1);
                List<decimal> heights = Interpret(n2, u2, shared2);
                foreach (decimal w in widths)
                    foreach (decimal h in heights)
                        AddCandidate(all, w, h, explicitUnit ? 40 : 30, text, m.Index, m.Length);
            }

            // 2. Подписанные ширина и высота.
            foreach (Hit w in widthHits)
            {
                foreach (decimal wv in Interpret(w.Number, w.Unit, null))
                {
                    bool paired = false;
                    foreach (Hit h in heightHits)
                    {
                        foreach (decimal hv in Interpret(h.Number, h.Unit, null))
                        {
                            if (IsValidWidth(wv) && IsValidHeight(hv))
                            {
                                int start = Math.Min(w.Index, h.Index);
                                int end = Math.Max(w.Index + w.Length, h.Index + h.Length);
                                AddCandidate(all, wv, hv, 50, text, start, end - start);
                                paired = true;
                            }
                        }
                    }
                    if (!paired)
                        AddCandidate(all, wv, null, 20, text, w.Index, w.Length);
                }
            }
            foreach (Hit h in heightHits)
            {
                foreach (decimal hv in Interpret(h.Number, h.Unit, null))
                    AddCandidate(all, null, hv, 20, text, h.Index, h.Length);
            }

            // 3. Площадь помогает восстановить недостающую сторону.
            if (areaHits.Count > 0)
            {
                List<decimal> areas = new List<decimal>();
                foreach (Hit a in areaHits)
                {
                    decimal av;
                    if (TryNumber(a.Number, out av) && av >= 0.2m && av <= 3000m)
                        areas.Add(Math.Round(av, 2));
                }
                foreach (decimal area in areas)
                {
                    foreach (Hit w in widthHits)
                        foreach (decimal wv in Interpret(w.Number, w.Unit, null))
                            if (IsValidWidth(wv) && wv > 0)
                                AddCandidate(all, wv, Math.Round(area / wv, 2), 25, text, w.Index, w.Length);
                    foreach (Hit h in heightHits)
                        foreach (decimal hv in Interpret(h.Number, h.Unit, null))
                            if (IsValidHeight(hv) && hv > 0)
                                AddCandidate(all, Math.Round(area / hv, 2), hv, 25, text, h.Index, h.Length);
                }
            }

            // Если есть полные пары, отбрасываем частичные варианты, совпадающие с ними по одной стороне.
            bool hasFull = all.Any(c => c.Width.HasValue && c.Height.HasValue);
            List<DimensionCandidate> filtered = new List<DimensionCandidate>();
            foreach (DimensionCandidate c in all)
            {
                if (hasFull && (!c.Width.HasValue || !c.Height.HasValue))
                {
                    bool covered = all.Any(f => f.Width.HasValue && f.Height.HasValue &&
                        ((c.Width.HasValue && f.Width.HasValue && f.Width.Value == c.Width.Value && !c.Height.HasValue) ||
                         (c.Height.HasValue && f.Height.HasValue && f.Height.Value == c.Height.Value && !c.Width.HasValue)));
                    if (covered)
                        continue;
                }
                filtered.Add(c);
            }

            // Дедупликация: для одинаковых (ширина, высота) оставляем вариант с лучшим весом.
            Dictionary<string, DimensionCandidate> best = new Dictionary<string, DimensionCandidate>();
            List<string> order = new List<string>();
            foreach (DimensionCandidate c in filtered)
            {
                string key = (c.Width.HasValue ? c.Width.Value.ToString("0.00", CultureInfo.InvariantCulture) : "-") + "|" +
                             (c.Height.HasValue ? c.Height.Value.ToString("0.00", CultureInfo.InvariantCulture) : "-");
                DimensionCandidate existing;
                if (best.TryGetValue(key, out existing))
                {
                    if (c.Score > existing.Score)
                        best[key] = c;
                }
                else
                {
                    best[key] = c;
                    order.Add(key);
                }
            }

            List<DimensionCandidate> result = order.Select(k => best[k])
                .OrderByDescending(c => c.Score)
                .Take(8)
                .ToList();
            return result;
        }

        private static string Normalize(string raw)
        {
            string t = raw.Replace('\u00A0', ' ').Replace('\u202F', ' ').Replace('\u2009', ' ').Replace('\u200B', ' ');
            t = t.Replace('×', 'x').Replace('х', 'x').Replace('Х', 'x').Replace('X', 'x');
            t = Regex.Replace(t, @"\s+", " ").Trim();
            // "5 200 мм" -> "5200 мм" (OCR иногда разделяет разряды пробелом)
            t = Regex.Replace(t, @"(?<![\d.,])(\d{1,2}) (\d{3})(?=\s*(?:мм|mm|см|cm)(?![а-яёa-z]))", "$1$2", Opt);
            return t;
        }

        private static List<Hit> MatchLabels(string text, Regex main, Regex shortForm)
        {
            List<Hit> hits = new List<Hit>();
            foreach (Match m in main.Matches(text))
            {
                hits.Add(new Hit
                {
                    Number = m.Groups[1].Value,
                    Unit = m.Groups[2].Success ? m.Groups[2].Value : null,
                    Index = m.Index,
                    Length = m.Length
                });
            }
            foreach (Match m in shortForm.Matches(text))
            {
                // Не дублируем то, что уже нашли по полному слову.
                bool duplicate = hits.Any(h => h.Index <= m.Index + 2 && h.Index + h.Length >= m.Index + 1 &&
                                               h.Number == m.Groups[1].Value);
                if (duplicate)
                    continue;
                hits.Add(new Hit
                {
                    Number = m.Groups[1].Value,
                    Unit = m.Groups[2].Success ? m.Groups[2].Value : null,
                    Index = m.Index,
                    Length = m.Length
                });
            }
            hits.Sort((a, b) => a.Index.CompareTo(b.Index));
            return hits;
        }

        private static List<decimal> Interpret(string number, string ownUnit, string sharedUnit)
        {
            List<decimal> result = new List<decimal>();
            decimal value;
            if (!TryNumber(number, out value))
                return result;

            if (ownUnit != null)
            {
                AddDistinct(result, ToMeters(value, ownUnit));
            }
            else
            {
                if (sharedUnit != null)
                    AddDistinct(result, ToMeters(value, sharedUnit));
                if (value >= 1000m)
                {
                    AddDistinct(result, value / 1000m);
                }
                else if (value >= 100m)
                {
                    AddDistinct(result, value / 100m);
                    AddDistinct(result, value / 1000m);
                }
                else if (value > 0m)
                {
                    AddDistinct(result, value);
                }
            }
            return result.Where(v => v > 0m).ToList();
        }

        private static void AddDistinct(List<decimal> list, decimal? value)
        {
            if (!value.HasValue)
                return;
            decimal rounded = Math.Round(value.Value, 3);
            if (!list.Contains(rounded))
                list.Add(rounded);
        }

        private static decimal? ToMeters(decimal value, string unit)
        {
            switch ((unit ?? "").ToLowerInvariant())
            {
                case "мм":
                case "mm":
                    return value / 1000m;
                case "см":
                case "cm":
                    return value / 100m;
                case "м":
                case "m":
                    return value;
                default:
                    return null;
            }
        }

        private static bool TryNumber(string s, out decimal value)
        {
            return decimal.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        }

        private static bool IsValidWidth(decimal w)
        {
            return w >= 0.2m && w <= 100m;
        }

        private static bool IsValidHeight(decimal h)
        {
            return h >= 0.2m && h <= 30m;
        }

        private static void AddCandidate(List<DimensionCandidate> list, decimal? w, decimal? h, int score, string text, int index, int length)
        {
            decimal? rw = w.HasValue ? Math.Round(w.Value, 2) : (decimal?)null;
            decimal? rh = h.HasValue ? Math.Round(h.Value, 2) : (decimal?)null;
            if (rw.HasValue && !IsValidWidth(rw.Value))
                return;
            if (rh.HasValue && !IsValidHeight(rh.Value))
                return;
            if (!rw.HasValue && !rh.HasValue)
                return;

            string label;
            if (rw.HasValue && rh.HasValue)
                label = FormatNumber(rw.Value) + " × " + FormatNumber(rh.Value) + " м";
            else if (rw.HasValue)
                label = "ширина " + FormatNumber(rw.Value) + " м";
            else
                label = "высота " + FormatNumber(rh.Value) + " м";

            list.Add(new DimensionCandidate
            {
                Width = rw,
                Height = rh,
                Label = label,
                Source = Snippet(text, index, length),
                Score = score
            });
        }

        private static string FormatNumber(decimal v)
        {
            return v.ToString("0.##", CultureInfo.InvariantCulture).Replace('.', ',');
        }

        private static string Snippet(string text, int index, int length)
        {
            int start = Math.Max(0, index - 24);
            int end = Math.Min(text.Length, index + length + 24);
            string s = text.Substring(start, end - start).Trim();
            if (start > 0) s = "…" + s;
            if (end < text.Length) s = s + "…";
            if (s.Length > 110) s = s.Substring(0, 109) + "…";
            return s;
        }
    }

    /// <summary>Копирование приложенного чертежа в папку данных приложения.</summary>
    public static class AttachmentStore
    {
        public static string Root
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EcoRaschet", "attachments");
            }
        }

        public static string Save(string sourcePath)
        {
            if (string.IsNullOrWhiteSpace(sourcePath) || !File.Exists(sourcePath))
                throw new FileNotFoundException("Приложенный файл не найден.", sourcePath);

            Directory.CreateDirectory(Root);
            string ext = (Path.GetExtension(sourcePath) ?? "").ToLowerInvariant();
            string baseName = Sanitize(Path.GetFileNameWithoutExtension(sourcePath));
            if (baseName.Length > 60)
                baseName = baseName.Substring(0, 60);
            string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string dest = Path.Combine(Root, stamp + "_" + baseName + ext);
            int n = 2;
            while (File.Exists(dest))
            {
                dest = Path.Combine(Root, stamp + "_" + baseName + "_" + n + ext);
                n++;
            }
            File.Copy(sourcePath, dest, false);
            return dest;
        }

        private static string Sanitize(string s)
        {
            if (string.IsNullOrEmpty(s))
                return "file";
            foreach (char c in Path.GetInvalidFileNameChars())
                s = s.Replace(c, '_');
            s = s.Trim();
            return s.Length == 0 ? "file" : s;
        }
    }
}
