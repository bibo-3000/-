using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Forms;

namespace EcoRaschetDesktop
{
    // ---------- Настройки приложения ----------

    public static class AppSettings
    {
        static readonly string FilePath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "EcoRaschet", "settings.txt");
        public static string YandexKey = "", YandexFolder = "", YandexModel = "handwritten";
        static bool loaded;

        public static string SettingsPath { get { return FilePath; } }

        public static void EnsureLoaded()
        {
            if (loaded) return;
            loaded = true;
            try
            {
                if (File.Exists(FilePath))
                {
                    foreach (string ln in File.ReadAllLines(FilePath, Encoding.UTF8))
                    {
                        int p = ln.IndexOf('=');
                        if (p <= 0) continue;
                        string k = ln.Substring(0, p).Trim(), v = ln.Substring(p + 1).Trim();
                        if (k == "yandex_key") YandexKey = v;
                        else if (k == "yandex_folder") YandexFolder = v;
                        else if (k == "yandex_model" && v.Length > 0) YandexModel = v;
                    }
                }
            }
            catch { }
        }

        public static void Save()
        {
            loaded = true;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                StringBuilder sb = new StringBuilder();
                sb.AppendLine("yandex_key=" + OneLine(YandexKey));
                sb.AppendLine("yandex_folder=" + OneLine(YandexFolder));
                sb.AppendLine("yandex_model=" + OneLine(YandexModel));
                File.WriteAllText(FilePath, sb.ToString(), new UTF8Encoding(false));
            }
            catch { }
        }

        static string OneLine(string s) { return (s ?? "").Replace("\r", "").Replace("\n", "").Trim(); }

        public static bool OcrConfigured { get { EnsureLoaded(); return YandexKey.Length > 0 && YandexFolder.Length > 0; } }
    }

    // ---------- Мини-JSON (для ответа OCR) ----------

    static class MiniJson
    {
        public static object Parse(string s) { int i = 0; return ParseValue(s, ref i); }

        static void Ws(string s, ref int i) { while (i < s.Length && char.IsWhiteSpace(s[i])) i++; }

        static object ParseValue(string s, ref int i)
        {
            Ws(s, ref i);
            if (i >= s.Length) return null;
            char c = s[i];
            if (c == '{')
            {
                i++;
                Dictionary<string, object> d = new Dictionary<string, object>();
                Ws(s, ref i);
                if (i < s.Length && s[i] == '}') { i++; return d; }
                while (true)
                {
                    Ws(s, ref i);
                    string k = ParseString(s, ref i);
                    Ws(s, ref i);
                    if (i >= s.Length || s[i] != ':') throw new FormatException("JSON: ожидалось ':'");
                    i++;
                    d[k] = ParseValue(s, ref i);
                    Ws(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == '}') { i++; return d; }
                    throw new FormatException("JSON: ожидалось '}'");
                }
            }
            if (c == '[')
            {
                i++;
                List<object> a = new List<object>();
                Ws(s, ref i);
                if (i < s.Length && s[i] == ']') { i++; return a; }
                while (true)
                {
                    a.Add(ParseValue(s, ref i));
                    Ws(s, ref i);
                    if (i < s.Length && s[i] == ',') { i++; continue; }
                    if (i < s.Length && s[i] == ']') { i++; return a; }
                    throw new FormatException("JSON: ожидалось ']'");
                }
            }
            if (c == '"') return ParseString(s, ref i);
            if (i + 4 <= s.Length && string.CompareOrdinal(s, i, "true", 0, 4) == 0) { i += 4; return true; }
            if (i + 5 <= s.Length && string.CompareOrdinal(s, i, "false", 0, 5) == 0) { i += 5; return false; }
            if (i + 4 <= s.Length && string.CompareOrdinal(s, i, "null", 0, 4) == 0) { i += 4; return null; }
            int st = i;
            while (i < s.Length && "+-.eE0123456789".IndexOf(s[i]) >= 0) i++;
            if (st == i) throw new FormatException("JSON: неожиданный символ '" + c + "'");
            double num;
            if (double.TryParse(s.Substring(st, i - st), NumberStyles.Float, CultureInfo.InvariantCulture, out num)) return num;
            throw new FormatException("JSON: некорректное число");
        }

        static string ParseString(string s, ref int i)
        {
            if (i >= s.Length || s[i] != '"') throw new FormatException("JSON: ожидалась строка");
            i++;
            StringBuilder sb = new StringBuilder();
            while (i < s.Length)
            {
                char c = s[i++];
                if (c == '"') break;
                if (c != '\\') { sb.Append(c); continue; }
                if (i >= s.Length) break;
                char e = s[i++];
                if (e == '"') sb.Append('"');
                else if (e == '\\') sb.Append('\\');
                else if (e == '/') sb.Append('/');
                else if (e == 'b') sb.Append('\b');
                else if (e == 'f') sb.Append('\f');
                else if (e == 'n') sb.Append('\n');
                else if (e == 'r') sb.Append('\r');
                else if (e == 't') sb.Append('\t');
                else if (e == 'u' && i + 4 <= s.Length) { sb.Append((char)Convert.ToInt32(s.Substring(i, 4), 16)); i += 4; }
                else sb.Append(e);
            }
            return sb.ToString();
        }

        public static Dictionary<string, object> Obj(object o) { return o as Dictionary<string, object>; }
        public static List<object> Arr(object o) { return o as List<object>; }
        public static object Get(Dictionary<string, object> d, string k) { object v; return d != null && d.TryGetValue(k, out v) ? v : null; }
        public static string Str(Dictionary<string, object> d, string k) { object v = Get(d, k); return v == null ? "" : v.ToString(); }

        public static double Num(Dictionary<string, object> d, string k)
        {
            object v = Get(d, k);
            if (v == null) return 0;
            if (v is double) return (double)v;
            double n;
            double.TryParse(v.ToString().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out n);
            return n;
        }
    }

    // ---------- OCR: страница с координатами слов ----------

    public sealed class OcrWord
    {
        public string Text = "";
        public double X1, Y1, X2, Y2;
        public double CX { get { return (X1 + X2) / 2; } }
        public double CY { get { return (Y1 + Y2) / 2; } }
        public double H { get { return Math.Max(1, Y2 - Y1); } }
    }

    public sealed class OcrLine
    {
        public string Text = "";
        public List<OcrWord> Words = new List<OcrWord>();
    }

    public sealed class OcrPage
    {
        public double Width, Height;
        public List<OcrLine> Lines = new List<OcrLine>();
        public string Text = "";

        public List<OcrWord> AllWords()
        {
            List<OcrWord> w = new List<OcrWord>();
            foreach (OcrLine l in Lines) w.AddRange(l.Words);
            return w;
        }
    }

    public sealed class OcrPageResult
    {
        public OcrPage Page;
        public string Error = "";
        public string Source = "";
    }

    // ---------- Яндекс Vision OCR ----------

    public static class YandexOcr
    {
        public const string Endpoint = "https://ai.api.cloud.yandex.net/ocr/v1/recognizeText";

        public static OcrPageResult RecognizeFile(string path)
        {
            AppSettings.EnsureLoaded();
            return RecognizeFile(path, AppSettings.YandexKey, AppSettings.YandexFolder, AppSettings.YandexModel);
        }

        public static OcrPageResult RecognizeFile(string path, string key, string folder, string model)
        {
            OcrPageResult r = new OcrPageResult();
            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(folder))
            {
                r.Error = "не заданы API-ключ и Folder ID (Настройки)";
                return r;
            }
            try
            {
                string ext = Path.GetExtension(path).ToLowerInvariant();
                byte[] prepared; string mime;
                if (ext == ".pdf") { prepared = File.ReadAllBytes(path); mime = "application/pdf"; }
                else
                {
                    string perr;
                    prepared = PrepareImage(path, out mime, out perr);
                    if (prepared == null) { r.Error = perr; return r; }
                }
                return RecognizeBytes(prepared, mime, key, folder, model);
            }
            catch (Exception ex) { r.Error = ex.Message; return r; }
        }

        public static OcrPageResult RecognizeBytes(byte[] bytes, string mime, string key, string folder, string model)
        {
            OcrPageResult r = new OcrPageResult();
            try { ServicePointManager.SecurityProtocol |= (SecurityProtocolType)3072; } catch { }
            if (string.IsNullOrWhiteSpace(key) || string.IsNullOrWhiteSpace(folder)) { r.Error = "не заданы API-ключ и Folder ID (Настройки)"; return r; }
            if (string.IsNullOrWhiteSpace(model)) model = "handwritten";
            string body = "{\"mimeType\":\"" + mime + "\",\"languageCodes\":[\"ru\",\"en\"],\"model\":\"" + model + "\",\"content\":\"" + Convert.ToBase64String(bytes) + "\"}";
            try
            {
                HttpWebRequest req = (HttpWebRequest)WebRequest.Create(Endpoint);
                req.Method = "POST";
                req.ContentType = "application/json";
                req.Accept = "application/json";
                req.Headers.Add("Authorization", "Api-Key " + key);
                req.Headers.Add("x-folder-id", folder);
                req.Timeout = 120000;
                req.ReadWriteTimeout = 120000;
                byte[] data = Encoding.UTF8.GetBytes(body);
                req.ContentLength = data.Length;
                using (Stream rs = req.GetRequestStream()) rs.Write(data, 0, data.Length);
                string respText;
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    respText = sr.ReadToEnd();
                OcrPage page = ParseResponse(respText, out r.Error);
                r.Page = page;
                return r;
            }
            catch (WebException wex)
            {
                try
                {
                    HttpWebResponse hr = wex.Response as HttpWebResponse;
                    if (hr != null)
                    {
                        int code = (int)hr.StatusCode;
                        string eb = "";
                        try
                        {
                            Stream es = hr.GetResponseStream();
                            if (es != null)
                                using (StreamReader sr = new StreamReader(es, Encoding.UTF8)) eb = sr.ReadToEnd();
                        }
                        catch { }
                        string msg = ExtractError(eb);
                        if (code == 401) r.Error = "неверный API-ключ (401)";
                        else if (code == 403) r.Error = "доступ запрещён (403): проверьте Folder ID и роль ai.vision.user" + (msg.Length > 0 ? " — " + msg : "");
                        else if (code == 429) r.Error = "превышен лимит запросов (429), попробуйте позже";
                        else if (code == 413) r.Error = "файл слишком большой для OCR (413)";
                        else r.Error = "HTTP " + code + (msg.Length > 0 ? ": " + msg : "");
                    }
                    else r.Error = wex.Message;
                }
                catch { r.Error = wex.Message; }
                return r;
            }
            catch (Exception ex) { r.Error = ex.Message; return r; }
        }

        static string ExtractError(string body)
        {
            try
            {
                Dictionary<string, object> root = MiniJson.Obj(MiniJson.Parse(body));
                if (root == null) return body.Length > 200 ? body.Substring(0, 200) : body;
                Dictionary<string, object> e = MiniJson.Obj(MiniJson.Get(root, "error"));
                if (e != null) { string m = MiniJson.Str(e, "message"); if (m.Length > 0) return m; }
                string m2 = MiniJson.Str(root, "message");
                if (m2.Length > 0) return m2;
            }
            catch { }
            return body.Length > 200 ? body.Substring(0, 200) : body;
        }

        /// <summary>Готовит фото к отправке: учитывает EXIF-поворот, ограничивает 16 Мп, перекодирует в JPEG.</summary>
        public static byte[] PrepareImage(string path, out string mime, out string error)
        {
            mime = "image/jpeg"; error = "";
            try
            {
                using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (Image src = Image.FromStream(fs, false, true))
                {
                    int ori = 1;
                    try
                    {
                        if (Array.IndexOf(src.PropertyIdList, 0x0112) >= 0)
                        {
                            PropertyItem pi = src.GetPropertyItem(0x0112);
                            if (pi.Value != null && pi.Value.Length > 0) ori = pi.Value[0];
                        }
                    }
                    catch { }
                    using (Bitmap work = new Bitmap(src))
                    {
                        if (ori == 2) work.RotateFlip(RotateFlipType.RotateNoneFlipX);
                        else if (ori == 3) work.RotateFlip(RotateFlipType.Rotate180FlipNone);
                        else if (ori == 4) work.RotateFlip(RotateFlipType.Rotate180FlipX);
                        else if (ori == 5) work.RotateFlip(RotateFlipType.Rotate90FlipX);
                        else if (ori == 6) work.RotateFlip(RotateFlipType.Rotate90FlipNone);
                        else if (ori == 7) work.RotateFlip(RotateFlipType.Rotate270FlipX);
                        else if (ori == 8) work.RotateFlip(RotateFlipType.Rotate270FlipNone);
                        int w = work.Width, h = work.Height;
                        if (w < 15 || h < 15) { error = "изображение слишком маленькое для распознавания"; return null; }
                        double mp = (double)w * h;
                        double scale = mp > 16000000.0 ? Math.Sqrt(16000000.0 / mp) : 1.0;
                        if (scale < 1.0)
                        {
                            int nw = Math.Max(1, (int)Math.Round(w * scale)), nh = Math.Max(1, (int)Math.Round(h * scale));
                            using (Bitmap small = new Bitmap(nw, nh, PixelFormat.Format24bppRgb))
                            {
                                using (Graphics g = Graphics.FromImage(small))
                                {
                                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                                    g.DrawImage(work, 0, 0, nw, nh);
                                }
                                return EncodeJpeg(small, 92L);
                            }
                        }
                        return EncodeJpeg(work, 92L);
                    }
                }
            }
            catch (Exception ex) { error = "не удалось подготовить изображение: " + ex.Message; return null; }
        }

        public static byte[] EncodeJpeg(Bitmap bmp, long quality)
        {
            ImageCodecInfo jpg = null;
            foreach (ImageCodecInfo c in ImageCodecInfo.GetImageEncoders())
                if (c.MimeType == "image/jpeg") { jpg = c; break; }
            using (MemoryStream ms = new MemoryStream())
            {
                if (jpg != null)
                {
                    using (EncoderParameters ep = new EncoderParameters(1))
                    {
                        ep.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, quality);
                        bmp.Save(ms, jpg, ep);
                    }
                }
                else bmp.Save(ms, ImageFormat.Jpeg);
                return ms.ToArray();
            }
        }

        static bool Box(Dictionary<string, object> bb, out double x1, out double y1, out double x2, out double y2)
        {
            x1 = y1 = x2 = y2 = double.NaN;
            if (bb == null) return false;
            List<object> verts = MiniJson.Arr(MiniJson.Get(bb, "vertices"));
            if (verts == null || verts.Count == 0) return false;
            double minx = double.MaxValue, miny = double.MaxValue, maxx = double.MinValue, maxy = double.MinValue;
            foreach (object vo in verts)
            {
                Dictionary<string, object> v = MiniJson.Obj(vo);
                if (v == null) continue;
                double x = MiniJson.Num(v, "x"), y = MiniJson.Num(v, "y");
                if (x < minx) minx = x;
                if (x > maxx) maxx = x;
                if (y < miny) miny = y;
                if (y > maxy) maxy = y;
            }
            if (minx == double.MaxValue) return false;
            x1 = minx; y1 = miny; x2 = maxx; y2 = maxy;
            return true;
        }

        public static OcrPage ParseResponse(string json, out string error)
        {
            error = "";
            Dictionary<string, object> root;
            try { root = MiniJson.Obj(MiniJson.Parse(json)); }
            catch (Exception ex) { error = "некорректный ответ OCR: " + ex.Message; return null; }
            if (root == null) { error = "пустой ответ OCR"; return null; }
            Dictionary<string, object> errObj = MiniJson.Obj(MiniJson.Get(root, "error"));
            if (errObj != null)
            {
                error = MiniJson.Str(errObj, "message");
                if (error.Length == 0) error = "ошибка OCR";
                return null;
            }
            Dictionary<string, object> res = root;
            Dictionary<string, object> inner = MiniJson.Obj(MiniJson.Get(root, "result"));
            if (inner != null) res = inner;
            Dictionary<string, object> ta = MiniJson.Obj(MiniJson.Get(res, "textAnnotation"));
            if (ta == null) { error = "в ответе OCR нет textAnnotation"; return null; }

            OcrPage page = new OcrPage();
            page.Width = MiniJson.Num(ta, "width");
            page.Height = MiniJson.Num(ta, "height");
            List<object> blocks = MiniJson.Arr(MiniJson.Get(ta, "blocks"));
            if (blocks != null)
            {
                foreach (object bo in blocks)
                {
                    Dictionary<string, object> block = MiniJson.Obj(bo);
                    if (block == null) continue;
                    List<object> lines = MiniJson.Arr(MiniJson.Get(block, "lines"));
                    if (lines == null) continue;
                    foreach (object lo in lines)
                    {
                        Dictionary<string, object> ld = MiniJson.Obj(lo);
                        if (ld == null) continue;
                        OcrLine line = new OcrLine();
                        line.Text = MiniJson.Str(ld, "text");
                        double lx1, ly1, lx2, ly2;
                        bool hasBox = Box(MiniJson.Obj(MiniJson.Get(ld, "boundingBox")), out lx1, out ly1, out lx2, out ly2);
                        List<object> words = MiniJson.Arr(MiniJson.Get(ld, "words"));
                        if (words != null)
                        {
                            foreach (object wo in words)
                            {
                                Dictionary<string, object> wd = MiniJson.Obj(wo);
                                if (wd == null) continue;
                                string wt = MiniJson.Str(wd, "text");
                                if (wt.Length == 0) continue;
                                OcrWord w = new OcrWord();
                                w.Text = wt;
                                double x1, y1, x2, y2;
                                if (Box(MiniJson.Obj(MiniJson.Get(wd, "boundingBox")), out x1, out y1, out x2, out y2))
                                {
                                    w.X1 = x1; w.Y1 = y1; w.X2 = x2; w.Y2 = y2;
                                }
                                else if (hasBox)
                                {
                                    // Слово без своей рамки — делим рамку строки пропорционально длине.
                                    int total = 0;
                                    foreach (char ch in wt) total += 1;
                                    total = Math.Max(1, total);
                                    double frac = (double)total / Math.Max(1, line.Text.Length);
                                    w.X1 = lx1; w.X2 = lx1 + (lx2 - lx1) * frac; w.Y1 = ly1; w.Y2 = ly2;
                                }
                                else { w.X1 = 0; w.Y1 = 0; w.X2 = 0; w.Y2 = 1; }
                                line.Words.Add(w);
                            }
                        }
                        if (line.Words.Count > 0 && string.IsNullOrWhiteSpace(line.Text))
                            line.Text = JoinWords(line.Words);
                        if (line.Words.Count == 0 && line.Text.Trim().Length > 0)
                        {
                            string[] parts = line.Text.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                            int total = 0;
                            foreach (string p in parts) total += p.Length + 1;
                            if (total <= 0) total = 1;
                            double x0 = hasBox ? lx1 : 0, wpx = hasBox ? (lx2 - lx1) : parts.Length * 10;
                            double cur = x0;
                            foreach (string p in parts)
                            {
                                OcrWord w = new OcrWord();
                                w.Text = p;
                                w.X1 = cur; w.X2 = cur + wpx * (p.Length + 1) / total;
                                w.Y1 = hasBox ? ly1 : 0; w.Y2 = hasBox ? ly2 : 1;
                                cur = w.X2;
                                line.Words.Add(w);
                            }
                        }
                        if (line.Words.Count > 0) page.Lines.Add(line);
                    }
                }
            }
            page.Text = MiniJson.Str(ta, "fullText");
            if (page.Text.Trim().Length == 0) page.Text = MiniJson.Str(ta, "text");
            if (page.Text.Trim().Length == 0)
            {
                StringBuilder sb = new StringBuilder();
                foreach (OcrLine l in page.Lines) sb.AppendLine(l.Text);
                page.Text = sb.ToString().Trim();
            }
            if (page.Width <= 0 || page.Height <= 0)
            {
                double mw = 0, mh = 0;
                foreach (OcrWord w in page.AllWords()) { if (w.X2 > mw) mw = w.X2; if (w.Y2 > mh) mh = w.Y2; }
                if (page.Width <= 0) page.Width = mw;
                if (page.Height <= 0) page.Height = mh;
            }
            return page;
        }

        static string JoinWords(List<OcrWord> words)
        {
            StringBuilder sb = new StringBuilder();
            foreach (OcrWord w in words)
            {
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(w.Text);
            }
            return sb.ToString();
        }
    }

    // ---------- Разбор замерного листа ----------

    public sealed class SheetItem
    {
        public string Name = "", Unit = "шт";
        public decimal Qty = 1, Price = 0;
        public SheetItem() { }
        public SheetItem(string name, string unit, decimal qty, decimal price) { Name = name; Unit = unit; Qty = qty; Price = price; }
        public decimal Sum { get { return Qty * Price; } }
    }

    public sealed class SheetData
    {
        public string Customer = "", Address = "", Phone = "", Factura = "";
        public decimal? Area, AreaTotal;
        public List<SheetItem> Items = new List<SheetItem>();
        public string RecognizedText = "";

        public bool HasClientData
        {
            get { return Customer.Length > 0 || Address.Length > 0 || Phone.Length > 0 || Factura.Length > 0 || Area != null || Items.Count > 0; }
        }
    }

    public static class SheetParser
    {
        static readonly string[] HeaderWords = new string[]{
            "заказчик","заказчика","адрес","адреса","телефон","телефона","фактура","фактуры",
            "площадь","дата","замерный","экспотолки","экопотолки","натяжные потолки"
        };
        static readonly string[] FieldLabelStarts = new string[]{
            "заказчик","адрес","телефон","фактура","площадь","дата","замерный","экспотолки","экопотолки"
        };

        static string Fold(string s)
        {
            if (s == null) return "";
            s = s.ToLowerInvariant();
            return s.Replace('ё', 'е');
        }

        static string NormAlpha(string s)
        {
            if (s == null) return "";
            StringBuilder sb = new StringBuilder();
            foreach (char c in s)
                if (char.IsLetter(c)) sb.Append(char.ToLowerInvariant(c == 'ё' || c == 'Ё' ? 'е' : c));
            return sb.ToString();
        }

        static bool Levenshtein1(string a, string b)
        {
            if (a == null || b == null) return false;
            if (a.Length == b.Length)
            {
                int d = 0;
                for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) d++;
                return d <= 1;
            }
            if (Math.Abs(a.Length - b.Length) != 1) return false;
            string s = a.Length < b.Length ? a : b, l = a.Length < b.Length ? b : a;
            int ii = 0, j = 0, diff = 0;
            while (ii < s.Length && j < l.Length)
            {
                if (s[ii] == l[j]) { ii++; j++; }
                else { diff++; j++; if (diff > 1) return false; }
            }
            return true;
        }

        static bool LooksLikeHeader(string s)
        {
            string low = Fold(s);
            if (low.Length == 0) return false;
            foreach (string h in HeaderWords) if (low.Contains(h)) return true;
            return false;
        }

        static bool IsFieldLabelToken(string token, out int matchedLength)
        {
            matchedLength = 0;
            string na = NormAlpha(token);
            if (na.Length < 3) return false;
            foreach (string lb in FieldLabelStarts)
            {
                string flb = Fold(lb);
                if (na.StartsWith(flb) || Levenshtein1(na, flb) || (na.Length >= 4 && flb.StartsWith(na)))
                {
                    matchedLength = na.Length;
                    return true;
                }
            }
            return false;
        }

        static bool IsPrintedNoise(string token)
        {
            string na = NormAlpha(token);
            if (na.Length == 0)
            {
                // Подчёркивания и пунктуация — шум, но числа (например «17» или цифры телефона) — значимые данные.
                foreach (char c in (token ?? "")) if (char.IsDigit(c)) return false;
                return true;
            }
            if (na == "мкв" || na == "квм" || na == "mm" || na == "mm2") return true;
            return false;
        }

        static decimal? Num2(string s)
        {
            if (s == null) return null;
            s = s.Replace("\u00A0", " ").Replace("\u202F", " ").Replace(" ", "").Trim();
            if (s.Length == 0) return null;
            s = s.Replace("₽", "").Replace("руб.", "").Replace("руб", "").Replace("р.", "").TrimEnd('.');
            s = s.Replace(',', '.');
            if (s.Length == 0) return null;
            decimal v;
            if (!decimal.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return null;
            return v;
        }

        static string NormUnit(string raw)
        {
            string u = Fold((raw ?? "").Trim().Trim('.').Replace(" ", ""));
            if (u.Length == 0) return "";
            if (u == "м2" || u == "м²" || u == "m2" || u == "m²" || u == "квм" || u == "кв.м" || u == "кв") return "м²";
            if (u == "шт" || u == "штук" || u == "шт." || u == "pcs") return "шт";
            if (u == "м" || u == "m" || u == "пм" || u == "погм" || u == "пог.м" || u == "мп") return "м";
            if (u == "мм" || u == "mm") return "мм";
            if (u == "см" || u == "cm") return "см";
            if (u == "компл" || u == "комплект" || u == "к-т" || u == "кт") return "компл";
            if (u == "уп" || u == "упак" || u == "упаковка") return "уп";
            if (u == "рул" || u == "рулон") return "рул";
            if (u == "ед") return "ед";
            if (u == "метр" || u == "погм" || u == "пог.м") return "м";
            return "";
        }

        static string CleanName(string s)
        {
            s = (s ?? "").Trim().Trim('_', ':', '=', '-', '–', '—', ' ', ',', ';');
            s = Regex.Replace(s, @"\s+", " ");
            // Убираем случайный числовой «хвост» размеров, прилипший слева от названия.
            for (int k = 0; k < 3; k++)
            {
                Match lead = Regex.Match(s, @"^\d{1,4}(?:[.,]\d{1,3})?\s*(?:м|мм|см|m|mm)?\s+(?=[А-Яа-яЁёA-Za-z])");
                if (!lead.Success) break;
                s = s.Substring(lead.Length).TrimStart();
            }
            s = s.Trim('_', ':', '=', '-', '–', '—', ' ', ',', ';', '.');
            if (s.Length > 70) s = s.Substring(0, 70).Trim();
            if (s.Length > 0) s = char.ToUpperInvariant(s[0]) + s.Substring(1);
            return s;
        }

        sealed class NumToken
        {
            public decimal Value;
            public string Unit = "";
            public bool HasUnit { get { return Unit.Length > 0; } }
        }

        static List<NumToken> ValueTokens(string valPart)
        {
            List<NumToken> list = new List<NumToken>();
            MatchCollection ms = Regex.Matches(valPart, @"(?<![\d.,])(\d+(?:[.,]\d+)?)\s*([A-Za-zА-Яа-яЁё².]*)");
            foreach (Match m in ms)
            {
                decimal v;
                string num = m.Groups[1].Value.Replace(',', '.');
                if (!decimal.TryParse(num, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) continue;
                // «12.5.2020» и прочие даты в позиции не превращаем в количество.
                NumToken t = new NumToken();
                t.Value = v;
                string rawUnit = m.Groups[2].Success ? m.Groups[2].Value : "";
                t.Unit = NormUnit(rawUnit);
                list.Add(t);
            }
            return list;
        }

        public static SheetItem ParseItem(string line)
        {
            if (string.IsNullOrWhiteSpace(line)) return null;
            string s = Regex.Replace(line.Replace('\u00A0', ' ').Replace('\u202F', ' ').Trim(), @"\s+", " ");
            // «19 500» -> «19500» (разряды, разделённые пробелом)
            s = Regex.Replace(s, @"(?<=\d) (?=\d{3}(?!\d))", "");
            s = s.TrimStart('•', '*', '-', '—', '–', ' ').TrimEnd(';', ',', ' ');
            if (s.Length < 2) return null;
            if (LooksLikeHeader(s)) return null;

            int eq = s.IndexOf('=');
            int sep = eq;
            if (sep < 0)
            {
                Match cm = Regex.Match(s, @":\s*\d");
                if (cm.Success) sep = s.IndexOf(':', cm.Index);
            }

            if (sep < 0)
            {
                // Формат без знака «=»: «Карниз 6 м 15000»
                Match m2 = Regex.Match(s, @"^([^\d]+?)\s+(\d+(?:[.,]\d+)?)\s*(м²|м2|м|шт|мм|компл)\s+(\d[\d ]{2,})$", RegexOptions.IgnoreCase);
                if (m2.Success)
                {
                    decimal? q = Num2(m2.Groups[2].Value), sum = Num2(m2.Groups[4].Value);
                    if (q != null && sum != null && q.Value > 0)
                    {
                        string un = NormUnit(m2.Groups[3].Value);
                        if (un.Length == 0) un = "шт";
                        string nm = CleanName(m2.Groups[1].Value);
                        if (nm.Length == 0) return null;
                        return new SheetItem(nm, un, q.Value, Math.Round(sum.Value / q.Value, 2));
                    }
                }
                int letters = 0;
                foreach (char c in s) if (char.IsLetter(c)) letters++;
                if (letters < 3) return null;
                string onlyName = CleanName(s);
                if (onlyName.Length < 2) return null;
                return new SheetItem(onlyName, "шт", 1m, 0m);
            }

            string name = CleanName(s.Substring(0, sep));
            if (name.Length < 2) return null;
            int nameLetters = 0;
            foreach (char c in name) if (char.IsLetter(c)) nameLetters++;
            if (nameLetters < 2) return null;

            string valPart = s.Substring(sep + 1).Trim();
            List<NumToken> tokens = ValueTokens(valPart);
            if (tokens.Count == 0) return new SheetItem(name, "шт", 1m, 0m);

            if (tokens.Count == 1)
            {
                NumToken t = tokens[0];
                if (t.HasUnit) return new SheetItem(name, t.Unit, t.Value, 0m);
                if (t.Value >= 100m) return new SheetItem(name, "шт", 1m, t.Value);
                return new SheetItem(name, "шт", t.Value > 0m ? t.Value : 1m, 0m);
            }

            // Несколько чисел: последнее — сумма, перед ним — количество (предпочитаем число с единицей измерения).
            NumToken last = tokens[tokens.Count - 1];
            int qtyIdx = -1;
            for (int i = tokens.Count - 2; i >= 0; i--)
            {
                if (tokens[i].HasUnit) { qtyIdx = i; break; }
            }
            if (qtyIdx < 0) qtyIdx = tokens.Count - 2;
            NumToken qtyTok = tokens[qtyIdx];
            decimal qty = qtyTok.Value;
            if (qty <= 0m) qty = 1m;
            string unit2 = qtyTok.HasUnit ? qtyTok.Unit : "шт";
            decimal total = last.Value;
            decimal price = total > 0m ? Math.Round(total / qty, 2) : 0m;
            return new SheetItem(name, unit2, qty, price);
        }

        static string RowText(List<OcrWord> row)
        {
            StringBuilder sb = new StringBuilder();
            foreach (OcrWord w in row)
            {
                string t = (w.Text ?? "").Trim();
                if (t.Length == 0) continue;
                if (sb.Length > 0) sb.Append(' ');
                sb.Append(t);
            }
            return Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
        }

        static double RowCY(List<OcrWord> row)
        {
            double s = 0;
            foreach (OcrWord w in row) s += w.CY;
            return row.Count > 0 ? s / row.Count : 0;
        }

        static List<List<OcrWord>> GroupRows(List<OcrWord> words)
        {
            List<OcrWord> sorted = new List<OcrWord>(words);
            sorted.Sort(delegate(OcrWord a, OcrWord b) { int c = a.CY.CompareTo(b.CY); if (c == 0) c = a.X1.CompareTo(b.X1); return c; });
            List<List<OcrWord>> rows = new List<List<OcrWord>>();
            List<OcrWord> cur = null;
            double cySum = 0;
            foreach (OcrWord w in sorted)
            {
                if (cur == null) { cur = new List<OcrWord>(); cur.Add(w); cySum = w.CY; continue; }
                double cy = cySum / cur.Count;
                double tol = Math.Max(10.0, Math.Min(cur[0].H, w.H) * 0.9);
                if (Math.Abs(w.CY - cy) <= tol) { cur.Add(w); cySum += w.CY; }
                else
                {
                    cur.Sort(delegate(OcrWord a, OcrWord b) { return a.X1.CompareTo(b.X1); });
                    rows.Add(cur);
                    cur = new List<OcrWord>(); cur.Add(w); cySum = w.CY;
                }
            }
            if (cur != null)
            {
                cur.Sort(delegate(OcrWord a, OcrWord b) { return a.X1.CompareTo(b.X1); });
                rows.Add(cur);
            }
            return rows;
        }

        static string CollectValueWords(List<OcrWord> row, double afterX, double maxX)
        {
            List<string> vals = new List<string>();
            foreach (OcrWord w in row)
            {
                if (w.X1 <= afterX) continue;
                if (w.X1 > maxX) break;
                string t = (w.Text ?? "").Trim();
                if (t.Length == 0) continue;
                if (t.IndexOfAny(new char[] { '_', '−' }) >= 0 && NormAlpha(t).Length == 0) continue;
                int ml;
                if (IsFieldLabelToken(t, out ml)) break;
                if (IsPrintedNoise(t)) continue;
                if (t.Trim('_', '.', ',', '-', '–', '—', ':').Length == 0) continue;
                vals.Add(t);
            }
            return string.Join(" ", vals.ToArray()).Trim();
        }

        static string CleanFieldValue(string v)
        {
            if (string.IsNullOrWhiteSpace(v)) return "";
            v = Regex.Replace(v, @"\s+", " ").Trim();
            v = v.Trim('_', ':', '-', '–', '—', ',', ';', ' ').Trim();
            // Сохраняем одиночную точку в конце сокращения («Бел Мат.»), лишние точки убираем.
            bool keepDot = v.EndsWith(".") && !v.EndsWith("..") && v.Length > 2 && char.IsLetter(v[v.Length - 2]);
            v = v.TrimEnd('.', ' ', '_', ':', '-', '–', '—');
            if (keepDot) v += ".";
            foreach (string h in FieldLabelStarts)
            {
                string low = Fold(v);
                if (low.StartsWith(h + " ") || low == h) return "";
            }
            if (NormAlpha(v).Length < 2 && !Regex.IsMatch(v, @"\d"))
                return ""; // ни букв, ни цифр — не значение (например, одни подчёркивания)
            if (v.Length > 140) v = v.Substring(0, 140).Trim();
            return v;
        }

        static string FindField(List<List<OcrWord>> rows, params string[] labels)
        {
            for (int r = 0; r < rows.Count; r++)
            {
                List<OcrWord> row = rows[r];
                for (int i = 0; i < row.Count; i++)
                {
                    string na = NormAlpha(row[i].Text);
                    if (na.Length < 3) continue;
                    bool hit = false;
                    foreach (string lb in labels)
                    {
                        string flb = Fold(lb);
                        if (na.StartsWith(flb) || Levenshtein1(na, flb) || (na.Length >= 4 && flb.StartsWith(na))) { hit = true; break; }
                    }
                    if (!hit) continue;

                    double maxX = double.MaxValue;
                    string v = CollectValueWords(row, row[i].X2 - 4, maxX);
                    v = CleanFieldValue(v);
                    if (v.Length > 0) return v;

                    // Значение могло попасть в соседнюю OCR-строку (рукописный текст выше/ниже печатной подписи).
                    int bestRow = -1;
                    double bestDy = double.MaxValue;
                    for (int dir = -1; dir <= 1; dir += 2)
                    {
                        int nr = r + dir;
                        if (nr < 0 || nr >= rows.Count) continue;
                        List<OcrWord> near = rows[nr];
                        if (near.Count == 0) continue;
                        double dy = Math.Abs(RowCY(near) - row[i].CY);
                        double h = Math.Max(12.0, row[i].H);
                        double limit = h * 2.6 + 24;
                        if (dy > limit) continue;
                        // Соседняя строка не должна быть другой печатной подписью.
                        bool otherLabel = false;
                        foreach (OcrWord w in near)
                        {
                            int ml;
                            string nna = NormAlpha(w.Text);
                            if (nna.Length >= 3 && IsFieldLabelToken(w.Text, out ml) && !Fold(w.Text).StartsWith(Fold(labels[0])))
                            { otherLabel = true; break; }
                        }
                        if (otherLabel) continue;
                        if (dy < bestDy) { bestDy = dy; bestRow = nr; }
                    }
                    if (bestRow >= 0)
                    {
                        v = CollectValueWords(rows[bestRow], row[i].X2 - 30, double.MaxValue);
                        v = CleanFieldValue(v);
                        if (v.Length > 0) return v;
                    }
                }
            }
            return "";
        }

        static string CleanPhone(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            StringBuilder sb = new StringBuilder();
            foreach (char c in s)
            {
                char ch = c;
                if (ch == 'O' || ch == 'o' || ch == 'О' || ch == 'о') ch = '0';
                else if (ch == 'З' || ch == 'з') ch = '3';
                if (char.IsDigit(ch) || ch == '+' || ch == '-' || ch == '(' || ch == ')') sb.Append(ch);
                else if (ch == ' ' || ch == '\u00A0') sb.Append(' ');
            }
            string res = Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
            int digits = 0;
            foreach (char c in res) if (char.IsDigit(c)) digits++;
            return digits >= 5 ? res : "";
        }

        static bool TryConsumeSLine(string rowText, SheetData d)
        {
            Match m = Regex.Match(rowText, @"(?:^|\s)[S5§$]\s*[=:]\s*(\d+(?:[.,]\d+)?)(?:\s*[=:]\s*([\d\s]+))?");
            if (!m.Success) return false;
            decimal? area = Num2(m.Groups[1].Value);
            if (area == null || area < 0.5m || area > 2000m) return false;
            d.Area = area;
            if (m.Groups[2].Success)
            {
                decimal? total = Num2(m.Groups[2].Value);
                if (total != null && total > 0)
                {
                    d.AreaTotal = total;
                    d.Items.Add(new SheetItem("Полотно (S = " + area.Value.ToString("0.##") + " м²)", "м²", area.Value, Math.Round(total.Value / area.Value, 2)));
                }
            }
            return true;
        }

        static bool IsRightColumnRow(List<OcrWord> row, double minX)
        {
            foreach (OcrWord w in row)
                if (w.X1 >= minX) return true;
            return false;
        }

        public static SheetData Parse(OcrPage page)
        {
            SheetData d = new SheetData();
            if (page == null) return d;
            d.RecognizedText = page.Text ?? "";
            List<OcrWord> words = page.AllWords();
            if (words.Count == 0 || page.Width <= 0 || page.Height <= 0) return ParsePlain(page.Text);

            double pageW = page.Width, pageH = page.Height;
            List<List<OcrWord>> rows = GroupRows(words);

            d.Customer = CleanFieldValue(FindField(rows, "заказчик", "заказчика"));
            d.Address = CleanFieldValue(FindField(rows, "адрес", "адреса"));
            d.Phone = CleanPhone(FindField(rows, "телефон", "телефона"));
            d.Factura = CleanFieldValue(FindField(rows, "фактура", "фактуры"));

            // Нижняя граница шапки — по строкам с печатными подписями.
            double headerBottom = 0;
            for (int r = 0; r < rows.Count; r++)
            {
                List<OcrWord> row = rows[r];
                bool isHeaderLabel = false;
                foreach (OcrWord w in row)
                {
                    string na = NormAlpha(w.Text);
                    if (na.Length < 3) continue;
                    foreach (string lb in FieldLabelStarts)
                    {
                        string flb = Fold(lb);
                        if (na.StartsWith(flb) || Levenshtein1(na, flb)) { isHeaderLabel = true; break; }
                    }
                    if (isHeaderLabel) break;
                }
                if (!isHeaderLabel) continue;
                double y2 = 0;
                foreach (OcrWord ww in row) if (ww.Y2 > y2) y2 = ww.Y2;
                if (y2 > headerBottom) headerBottom = y2;
            }
            if (headerBottom <= 0) headerBottom = pageH * 0.20;

            // Строка «S = 20 = 19500» — площадь и сумма полотна.
            int sRow = -1;
            double sLeft = 0;
            double colMinX = pageW * 0.48;
            for (int r = 0; r < rows.Count; r++)
            {
                List<OcrWord> row = rows[r];
                if (row.Count == 0) continue;
                if (row[0].X1 < colMinX) continue;
                string rt = RowText(row);
                if (TryConsumeSLine(rt, d)) { sRow = r; sLeft = row[0].X1; break; }
            }
            double rightLeft = sRow >= 0 ? Math.Max(pageW * 0.45, sLeft - 15) : pageW * 0.52;
            double itemsTop = sRow >= 0 ? RowCY(rows[sRow]) + rows[sRow][0].H * 0.35 : headerBottom;

            for (int r = 0; r < rows.Count; r++)
            {
                if (r == sRow) continue;
                List<OcrWord> row = rows[r];
                if (row.Count == 0) continue;
                if (RowCY(row) <= itemsTop) continue;
                // Отбрасываем слова из левой колонки (эскиз с размерами).
                List<OcrWord> filtered = new List<OcrWord>();
                foreach (OcrWord w in row) if (w.X1 >= rightLeft) filtered.Add(w);
                if (filtered.Count == 0) continue;
                string rt = RowText(filtered);
                if (rt.Length < 2) continue;
                if (LooksLikeHeader(rt)) continue;
                SheetItem it = ParseItem(rt);
                if (it != null) d.Items.Add(it);
            }

            bool anyGeometry = d.Customer.Length > 0 || d.Address.Length > 0 || d.Phone.Length > 0 || d.Factura.Length > 0
                || d.Area != null || d.Items.Count > 0;
            if (!anyGeometry) return ParsePlain(page.Text);
            return d;
        }

        public static SheetData ParsePlain(string text)
        {
            SheetData d = new SheetData();
            d.RecognizedText = text ?? "";
            if (string.IsNullOrWhiteSpace(text)) return d;
            bool areaLineSeen = false;
            foreach (string raw in text.Replace("\r", "\n").Split('\n'))
            {
                string ln = Regex.Replace(raw.Replace('\u00A0', ' ').Trim(), @"\s+", " ");
                if (ln.Length == 0) continue;
                Match m;
                if (d.Customer.Length == 0 && (m = Regex.Match(ln, @"^(?:заказчик|клиент|заказчика)\s*[:\-]?\s*(.+)$", RegexOptions.IgnoreCase)).Success
                    && NormAlpha(m.Groups[1].Value).Length >= 2 && !LooksLikeHeaderAfterFirst(ln, "заказчик", "клиент"))
                {
                    string v = CleanFieldValue(m.Groups[1].Value);
                    if (v.Length > 0) { d.Customer = v; continue; }
                }
                if (d.Address.Length == 0 && (m = Regex.Match(ln, @"^адрес\s*[:\-]?\s*(.+)$", RegexOptions.IgnoreCase)).Success)
                {
                    string v = CleanFieldValue(m.Groups[1].Value);
                    if (v.Length > 0) { d.Address = v; continue; }
                }
                if (d.Phone.Length == 0 && (m = Regex.Match(ln, @"^телефон\s*[:\-]?\s*(.+)$", RegexOptions.IgnoreCase)).Success)
                {
                    string v = CleanPhone(m.Groups[1].Value);
                    if (v.Length > 0) { d.Phone = v; continue; }
                }
                if (d.Factura.Length == 0 && (m = Regex.Match(ln, @"^фактура\s*[:\-]?\s*(.+)$", RegexOptions.IgnoreCase)).Success)
                {
                    string v = CleanFieldValue(m.Groups[1].Value);
                    if (v.Length > 0) { d.Factura = v; continue; }
                }
                if (LooksLikeHeader(ln)) continue;
                if (!areaLineSeen && ln.IndexOf('=') >= 0 && TryConsumeSLine(ln, d)) { areaLineSeen = true; continue; }
                if (ln.IndexOf('=') >= 0 || ln.IndexOf(':') >= 0)
                {
                    SheetItem it = ParseItem(ln);
                    if (it != null) d.Items.Add(it);
                }
            }
            return d;
        }

        static bool LooksLikeHeaderAfterFirst(string ln, params string[] firstLabels)
        {
            // Если после подписи в строке идёт следующая печатная подпись — это не значение, а слитая строка шапки.
            string low = Fold(ln);
            foreach (string h in new string[] { "адрес", "телефон", "фактура", "площадь", "дата" })
            {
                int p = low.IndexOf(h);
                if (p > 0) return true;
            }
            return false;
        }
    }

    // ---------- Окно «Проверка OCR» / ожидание ----------

    public sealed class WaitForm : Form
    {
        public WaitForm(string text)
        {
            FormBorderStyle = FormBorderStyle.None;
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(480, 96);
            BackColor = Color.White;
            ShowInTaskbar = false;
            Label l = new Label { Text = text, Dock = DockStyle.Top, Height = 60, TextAlign = ContentAlignment.MiddleCenter, Font = new Font("Segoe UI", 10, FontStyle.Bold), ForeColor = Color.FromArgb(20, 49, 39) };
            Panel inner = new Panel { Dock = DockStyle.Fill, Padding = new Padding(26, 0, 26, 18), BackColor = Color.White };
            ProgressBar pb = new ProgressBar { Dock = DockStyle.Bottom, Height = 14, Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 30 };
            inner.Controls.Add(pb);
            Controls.Add(inner);
            Controls.Add(l);
        }
    }

    // ---------- Настройки: Яндекс Vision OCR ----------

    public sealed class SettingsForm : Form
    {
        readonly TextBox keyBox = new TextBox(), folderBox = new TextBox();
        readonly ComboBox modelBox = new ComboBox();
        readonly Label status = new Label();

        public SettingsForm()
        {
            AppSettings.EnsureLoaded();
            Color forest = Color.FromArgb(20, 49, 39), green = Color.FromArgb(23, 121, 91), pale = Color.FromArgb(244, 247, 243);
            Text = "Настройки · ЭкоРасчёт";
            StartPosition = FormStartPosition.CenterParent;
            Size = new Size(660, 560);
            MinimumSize = new Size(640, 540);
            BackColor = pale;
            Font = new Font("Segoe UI", 9);
            ShowInTaskbar = false;
            MaximizeBox = false;
            MinimizeBox = false;
            AutoScaleMode = AutoScaleMode.Dpi;
            AutoScaleDimensions = new SizeF(96F, 96F);

            Controls.Add(new Label { Text = "Распознавание замерных листов", Font = new Font("Segoe UI", 13, FontStyle.Bold), ForeColor = forest, AutoSize = true, Location = new Point(20, 16) });
            Controls.Add(new Label
            {
                Text = "Фото замерных листов, сканы и PDF без текстового слоя распознаются через Yandex Vision OCR. Укажите API-ключ сервисного аккаунта (роль ai.vision.user) и Folder ID каталога. Запросы к OCR платные (тарифицируются по страницам). Ключ хранится только на этом компьютере в файле настроек.\r\nЕсли ключ не задан, для сканов и фото используется локальный OCR Windows (он хуже читает рукописный текст).",
                AutoSize = true, MaximumSize = new Size(610, 0), ForeColor = Color.DimGray, Location = new Point(20, 52)
            });

            int y = 150;
            Controls.Add(new Label { Text = "API-ключ (Api-Key)", ForeColor = Color.FromArgb(75, 90, 81), AutoSize = true, Location = new Point(20, y) });
            keyBox.SetBounds(20, y + 22, 610, 28); keyBox.UseSystemPasswordChar = true; keyBox.Text = AppSettings.YandexKey; keyBox.Font = new Font("Consolas", 10); Controls.Add(keyBox);
            CheckBox show = new CheckBox { Text = "Показать ключ", AutoSize = true, Location = new Point(20, y + 54), ForeColor = Color.Gray };
            show.CheckedChanged += delegate { keyBox.UseSystemPasswordChar = !show.Checked; };
            Controls.Add(show);
            y += 88;
            Controls.Add(new Label { Text = "Folder ID (идентификатор каталога)", ForeColor = Color.FromArgb(75, 90, 81), AutoSize = true, Location = new Point(20, y) });
            folderBox.SetBounds(20, y + 22, 610, 28); folderBox.Text = AppSettings.YandexFolder; folderBox.Font = new Font("Consolas", 10); Controls.Add(folderBox);
            y += 64;
            Controls.Add(new Label { Text = "Модель распознавания", ForeColor = Color.FromArgb(75, 90, 81), AutoSize = true, Location = new Point(20, y) });
            modelBox.DropDownStyle = ComboBoxStyle.DropDownList;
            modelBox.Items.AddRange(new object[] {
                "handwritten — рукописный и печатный текст (для замерных листов)",
                "page — печатный текст (универсальная)"
            });
            modelBox.SelectedIndex = AppSettings.YandexModel == "page" ? 1 : 0;
            modelBox.SetBounds(20, y + 22, 610, 28); Controls.Add(modelBox);

            status.AutoSize = true; status.MaximumSize = new Size(610, 0); status.Location = new Point(20, 428); status.ForeColor = Color.Gray; status.Text = ""; Controls.Add(status);

            Button save = MakeButton("Сохранить", true, 150); save.SetBounds(310, 480, 150, 38);
            Button test = MakeButton("Проверить подключение", false, 200); test.SetBounds(20, 480, 200, 38);
            Button cancel = MakeButton("Отмена", false, 110); cancel.SetBounds(470, 480, 110, 38);
            save.Click += delegate
            {
                AppSettings.YandexKey = keyBox.Text.Trim();
                AppSettings.YandexFolder = folderBox.Text.Trim();
                AppSettings.YandexModel = modelBox.SelectedIndex == 1 ? "page" : "handwritten";
                AppSettings.Save();
                DialogResult = DialogResult.OK;
                Close();
            };
            test.Click += delegate { TestConnection(keyBox.Text.Trim(), folderBox.Text.Trim(), modelBox.SelectedIndex == 1 ? "page" : "handwritten"); };
            cancel.DialogResult = DialogResult.Cancel;
            Controls.Add(save); Controls.Add(test); Controls.Add(cancel);
            CancelButton = cancel;
        }

        static Button MakeButton(string text, bool primary, int width)
        {
            Button b = new Button { Text = text, Width = width, Height = 36, FlatStyle = FlatStyle.Flat, BackColor = primary ? Color.FromArgb(23, 121, 91) : Color.White, ForeColor = primary ? Color.White : Color.FromArgb(20, 49, 39), Font = new Font("Segoe UI", 9, FontStyle.Bold), Cursor = Cursors.Hand };
            b.FlatAppearance.BorderColor = Color.FromArgb(23, 121, 91);
            return b;
        }

        static byte[] MakeTestImage()
        {
            using (Bitmap bmp = new Bitmap(560, 120))
            using (Graphics g = Graphics.FromImage(bmp))
            using (Font f = new Font("Arial", 24, FontStyle.Bold))
            using (MemoryStream ms = new MemoryStream())
            {
                g.Clear(Color.White);
                g.DrawString("Проверка OCR 12345", f, Brushes.Black, 20, 35);
                bmp.Save(ms, ImageFormat.Png);
                return ms.ToArray();
            }
        }

        void TestConnection(string key, string folder, string model)
        {
            if (key.Length == 0 || folder.Length == 0)
            {
                status.ForeColor = Color.FromArgb(150, 90, 20);
                status.Text = "Сначала укажите API-ключ и Folder ID.";
                return;
            }
            Cursor = Cursors.WaitCursor;
            status.ForeColor = Color.Gray;
            status.Text = "Проверяем подключение…";
            status.Refresh();
            Application.DoEvents();
            try
            {
                OcrPageResult res = YandexOcr.RecognizeBytes(MakeTestImage(), "image/png", key, folder, model);
                if (res.Page != null && res.Page.Text.Trim().Length > 0)
                {
                    status.ForeColor = Color.FromArgb(23, 121, 91);
                    status.Text = "✓ Подключение работает. Распознано: «" + Regex.Replace(res.Page.Text.Trim(), @"\s+", " ") + "»";
                }
                else
                {
                    status.ForeColor = Color.FromArgb(150, 90, 20);
                    status.Text = "✗ Не удалось: " + (res.Error.Length > 0 ? res.Error : "пустой ответ OCR");
                }
            }
            finally { Cursor = Cursors.Default; }
        }
    }
}

