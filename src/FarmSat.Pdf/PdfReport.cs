using System.Globalization;
using FarmSat.Core;
using FarmSat.Core.Analysis;
using FarmSat.Core.Reports;
using SkiaSharp;

namespace FarmSat.Pdf;

/// <summary>
/// A printable A4 report in Arabic (right to left) or English: the summary, the field on the map coloured by NDVI,
/// the health classes, the facts, and, when given, the trend over time with its alerts.
/// </summary>
public static class PdfReport
{
    private const float PageW = 595, PageH = 842, Margin = 40;
    private static readonly SKColor Ink = new(0x1d, 0x2a, 0x1f), Muted = new(0x5b, 0x6b, 0x5e), Line = new(0xdf, 0xe6, 0xdf);
    private static readonly SKColor Green = new(0x1a, 0x98, 0x50), AlertInk = new(0x9a, 0x34, 0x12), WipBg = new(0xff, 0xf4, 0xd6);

    private static readonly Lazy<(SKTypeface Regular, SKTypeface Bold)> Faces = new(() =>
        (LoadFace("IBMPlexSansArabic-Regular.ttf"), LoadFace("IBMPlexSansArabic-Bold.ttf")));

    private static SKTypeface LoadFace(string file)
    {
        using var s = typeof(PdfReport).Assembly.GetManifestResourceStream($"FarmSat.Pdf.Fonts.{file}")
            ?? throw new InvalidOperationException($"Font {file} is missing from the assembly.");
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return SKTypeface.FromData(SKData.CreateCopy(ms.ToArray())) ?? throw new InvalidOperationException($"Font {file} could not be read.");
    }

    private sealed record Words(
        string Title, string Field, string Area, string ImageDate, string Cloud, string NdviMean, string NdviMedian,
        string SaviMean, string NdmiMean, string Water, string Source, string Classes, string MapCaption, string LegendLow, string LegendHigh,
        string Trend, string TrendCaption, string Moisture, string WaterTrend, string NoAlerts, string Alerts, string Generated, string Page);

    private static readonly Words Ar = new("تقرير حالة الزرع", "الأرض", "المساحة", "تاريخ الصورة", "سحاب فوق الأرض",
        "متوسط NDVI", "وسيط NDVI", "متوسط SAVI", "رطوبة الزرع (NDMI)", "ميه مكشوفة (NDWI)", "المصدر", "توزيع الأرض", "الأرض ملونة حسب NDVI",
        "رمل", "زرع كثيف", "صحة الزرع على مدار الوقت", "متوسط NDVI لكل صورة واضحة، والمساحة الخضرا الفاتحة هي نص الأرض اللي في النص (80%)",
        "رطوبة الزرع (NDMI) على مدار الوقت",
        "الميه المكشوفة (NDWI) على مدار الوقت",
        "مفيش تنبيهات.", "تنبيهات", "اتعمل بـ FarmSat", "صفحة");

    private static readonly Words En = new("Crop health report", "Field", "Area", "Image date", "Cloud over the field",
        "NDVI mean", "NDVI median", "SAVI mean", "Moisture (NDMI)", "Open water (NDWI)", "Source", "How the field splits", "The field coloured by NDVI",
        "sand", "dense crop", "Crop health over time", "Median NDVI for each clear image; the light band is the middle 80% of the field",
        "Crop moisture (NDMI) over time",
        "Open water (NDWI) over time",
        "No health alerts.", "Alerts", "Made with FarmSat", "Page");

    public static byte[] Render(AnalysisResult r, TrendResult? trend = null, string lang = "ar", FarmSat.Core.Crops.CropPlan? crop = null)
    {
        bool rtl = lang != "en";
        var w = rtl ? Ar : En;
        var (regular, bold) = Faces.Value;
        using var text = new BidiText(regular, bold);
        using var ms = new MemoryStream();
        var meta = new SKDocumentPdfMetadata
        {
            Title = $"FarmSat: {r.FieldName}",
            Author = "FarmSat",
            Creator = "FarmSat " + typeof(PdfReport).Assembly.GetName().Version?.ToString(3),
            Subject = "Crop health from Sentinel-2 (NDVI, SAVI)",
            Creation = DateTime.UtcNow,
            Modified = DateTime.UtcNow,
            RasterDpi = 150,
        };
        using (var doc = SKDocument.CreatePdf(ms, meta))
        {
            var page = new PageWriter(doc, text, rtl, w, r);
            page.Header();
            page.Summary(rtl ? r.Summary.HeadlineAr : r.Summary.HeadlineEn, rtl ? r.Summary.DetailsAr : r.Summary.DetailsEn);
            if (crop is not null) page.Crop(FarmSat.Core.Crops.CropAssessor.Assess(crop, r, DateOnly.FromDateTime(DateTime.UtcNow)));
            page.MapAndFacts();
            page.Classes();
            if (trend is not null) page.Trend(trend, crop);
            page.Finish();
            doc.Close();
        }
        return ms.ToArray();
    }

    private sealed record MultiWords(string Title, string Subtitle, string Rank, string Field, string Area, string Date,
        string Ndvi, string Weak, string Status, string Weak_, string Moderate, string Good, string Bare, string NoImage,
        string NoResultTitle, string Order, string RankOf);

    private static readonly MultiWords MultiAr = new("تقرير الأراضي", "{0} أرض، المساحة كلها {1} هكتار", "#", "الأرض", "المساحة (هكتار)",
        "تاريخ الصورة", "NDVI", "زرع ضعيف", "الحالة", "ضعيفة", "متوسطة", "كويسة", "مش مزروعة", "مفيش صورة",
        "أراضي من غير نتيجة",
        "الترتيب: الأرض اللي محتاجة تبص عليها الأول فوق، وبعدين المتوسطة، وبعدين الكويسة، واللي مش مزروعة في الآخر. كل أرض ليها صفحة بعد كده.",
        "ترتيبها {0} من {1} في تقرير الأراضي");

    private static readonly MultiWords MultiEn = new("Fields report", "{0} fields, {1} ha in all", "#", "Field", "Area (ha)",
        "Image date", "NDVI", "Weak crop", "Status", "Weak", "Moderate", "Healthy", "Not planted", "No image",
        "Fields with no result",
        "Order: the field that needs a look first is on top, then moderate, then healthy, and fields not planted yet last. Each field has its own page after this one.",
        "Number {0} of {1} in the fields report");

    /// <summary>Several fields: a ranked summary table first, then one page per field with its map and numbers.</summary>
    public static byte[] RenderMany(MultiFieldResult m, string lang = "ar")
    {
        var withResult = m.Fields.Where(f => f.Result is not null).ToList();
        if (withResult.Count == 0) throw new ArgumentException("No field has a result to report.");
        bool rtl = lang != "en";
        var w = rtl ? Ar : En;
        var mw = rtl ? MultiAr : MultiEn;
        var (regular, bold) = Faces.Value;
        using var text = new BidiText(regular, bold);
        using var ms = new MemoryStream();
        var meta = new SKDocumentPdfMetadata
        {
            Title = $"FarmSat: {m.Fields.Count} fields",
            Author = "FarmSat",
            Creator = "FarmSat " + typeof(PdfReport).Assembly.GetName().Version?.ToString(3),
            Subject = "Crop health from Sentinel-2 for several fields",
            Creation = DateTime.UtcNow,
            Modified = DateTime.UtcNow,
            RasterDpi = 150,
        };
        using (var doc = SKDocument.CreatePdf(ms, meta))
        {
            var page = new PageWriter(doc, text, rtl, w, withResult[0].Result!);
            page.Header(mw.Title, string.Format(CultureInfo.InvariantCulture, mw.Subtitle, m.Fields.Count, m.TotalAreaHectares.ToString("0.0", CultureInfo.InvariantCulture)));
            page.Summary(rtl ? m.HeadlineAr : m.HeadlineEn, [mw.Order]);
            page.Ranking(m, mw);
            foreach (var f in withResult)
            {
                var r = f.Result!;
                page.StartField(r);
                page.Header(title: r.FieldName, subtitle: string.Format(CultureInfo.InvariantCulture, mw.RankOf, f.Rank, m.Fields.Count));
                page.Summary(rtl ? r.Summary.HeadlineAr : r.Summary.HeadlineEn, rtl ? r.Summary.DetailsAr : r.Summary.DetailsEn);
                page.MapAndFacts();
                page.Classes();
            }
            page.Finish();
            doc.Close();
        }
        return ms.ToArray();
    }

    private static SKColor StatusColor(string? status) => status switch
    {
        "weak" => new SKColor(0xf1, 0xa3, 0x40),
        "moderate" => new SKColor(0xa6, 0xd9, 0x6a),
        "good" => new SKColor(0x1a, 0x98, 0x50),
        "bare" => new SKColor(0xb3, 0x58, 0x06),
        _ => new SKColor(0xb9, 0xc4, 0xba),
    };

    private sealed class PageWriter(SKDocument doc, BidiText text, bool rtl, Words w, AnalysisResult first)
    {
        private AnalysisResult r = first;
        private SKCanvas? _c;
        private float _y;
        private int _page;
        private const float Width = PageW - 2 * Margin;

        private SKCanvas C => _c ?? NewPage();

        private SKCanvas NewPage()
        {
            if (_c is not null) { Footer(); doc.EndPage(); }
            _c = doc.BeginPage(PageW, PageH);
            _page++;
            _y = Margin;
            return _c;
        }

        private void Need(float height)
        {
            if (_c is null || _y + height > PageH - Margin - 30) NewPage();
        }

        // Start edge: right in Arabic, left in English.
        private float StartX => rtl ? PageW - Margin : Margin;

        private void Text(string s, float size, SKColor color, bool bold = false, float indent = 0, bool? dir = null)
        {
            foreach (var line in text.Wrap(s, Width - indent, size, bold))
            {
                Need(size * 1.6f);
                _y += size * 1.35f;
                text.Draw(C, line, rtl ? StartX - indent : StartX + indent, _y, size, color, bold, alignRight: rtl, rtl: dir ?? rtl);
                _y += size * 0.25f;
            }
        }

        /// <summary>Ends the page and starts a new one for another field; the footer of each page credits its own image.</summary>
        public void StartField(AnalysisResult next)
        {
            if (_c is not null) NewPage();
            r = next;
        }

        public void Ranking(MultiFieldResult m, MultiWords mw)
        {
            // Column widths from the start edge (right in Arabic): # | field | area | date | NDVI | weak | status.
            float[] widths = [22, 148, 79, 72, 46, 60, 88];
            string[] heads = [mw.Rank, mw.Field, mw.Area, mw.Date, mw.Ndvi, mw.Weak, mw.Status];
            float RowX(int col) => widths.Take(col).Sum();
            float X(int col) => rtl ? PageW - Margin - RowX(col) : Margin + RowX(col);
            const float rowH = 18;

            void Cells(string[] cells, bool head, SKColor? dot)
            {
                Need(rowH + 4);
                var c = C;
                float base_ = _y + 12.5f;
                for (int i = 0; i < cells.Length; i++)
                {
                    string s = cells[i];
                    float max = widths[i] - 6;
                    var lines = text.Wrap(s, max, 9, head);
                    if (lines.Count > 1) s = lines[0].TrimEnd() + "…";
                    float x = X(i);
                    if (i == cells.Length - 1 && dot is { } d)
                    {
                        using var dp = new SKPaint { Color = d, IsAntialias = true };
                        c.DrawCircle(rtl ? x - 4 : x + 4, base_ - 3, 3.5f, dp);
                        x = rtl ? x - 12 : x + 12;
                    }
                    // Numbers read left to right in both languages; a field name takes the direction of its own words.
                    bool? dir = head || i == cells.Length - 1 ? rtl : i == 1 ? null : false;
                    text.Draw(c, s, x, base_, 9, head ? Muted : Ink, head, alignRight: rtl, rtl: dir);
                }
                _y += rowH;
                using var lp = new SKPaint { Color = Line, StrokeWidth = 0.6f };
                c.DrawLine(Margin, _y, PageW - Margin, _y, lp);
            }

            Cells(heads, head: true, dot: null);
            foreach (var f in m.Fields)
            {
                var r0 = f.Result;
                string status = r0?.Summary.Status switch
                {
                    "weak" => mw.Weak_, "moderate" => mw.Moderate, "good" => mw.Good, "bare" => mw.Bare, _ => mw.NoImage,
                };
                Cells(
                [
                    f.Rank.ToString(CultureInfo.InvariantCulture),
                    f.Field.Name,
                    f.Field.AreaHectares().ToString("0.0", CultureInfo.InvariantCulture),
                    r0?.Scene.Datetime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "–",
                    r0?.Ndvi.Mean.ToString("0.00", CultureInfo.InvariantCulture) ?? "–",
                    r0 is null ? "–" : Pct.Of(r0.Classes.First(c => c.Key == "weak").Share),
                    status,
                ], head: false, dot: StatusColor(r0?.Summary.Status));
            }
            _y += 10;

            var failed = m.Fields.Where(f => f.Result is null).ToList();
            if (failed.Count > 0)
            {
                Text(mw.NoResultTitle, 11, Ink, bold: true);
                foreach (var f in failed)
                {
                    Text(f.Field.Name, 9, Ink, bold: true, indent: 6);
                    Text(f.Error ?? "", 9, Muted, indent: 6, dir: false); // the reason is in English
                }
            }
        }

        public void Header(string? title = null, string? subtitle = null)
        {
            Need(90);
            var c = C;
            using var bar = new SKPaint { Color = Green };
            c.DrawRect(0, 0, PageW, 6, bar);
            _y += 22;
            text.Draw(c, "FarmSat", rtl ? Margin : PageW - Margin, _y, 13, Green, bold: true, alignRight: !rtl, rtl: false);
            text.Draw(c, title ?? w.Title, StartX, _y, 20, Ink, bold: true, alignRight: rtl, rtl: rtl);
            _y += 22;
            text.Draw(c, subtitle ?? $"{w.Field}: {r.FieldName}", StartX, _y, 11, Muted, alignRight: rtl, rtl: rtl);
            _y += 12;

            // The notice stays in English in every language.
            using var bg = new SKPaint { Color = WipBg };
            c.DrawRoundRect(new SKRect(Margin, _y, PageW - Margin, _y + 22), 5, 5, bg);
            text.Draw(c, ReportWriter.Disclaimer, Margin + 8, _y + 15, 9, Muted, rtl: false);
            _y += 32;
        }

        public void Summary(string headline, IReadOnlyList<string> details)
        {
            Text(headline, 15, Ink, bold: true);
            foreach (var d in details) Text("• " + d, 11, Ink, indent: 6);
            _y += 8;
        }

        /// <summary>The crop the user named: its stage, and the field set against what is normal for it.</summary>
        public void Crop(FarmSat.Core.Crops.CropAssessment a)
        {
            Text(rtl ? $"المحصول: {a.NameAr}" : $"Crop: {a.NameEn}", 12, Ink, bold: true);
            foreach (var line in rtl ? a.LinesAr : a.LinesEn) Text("• " + line, 10, a.Status is "below" or "far-below" ? AlertInk : Ink, indent: 6);
            Text(rtl ? a.NoteAr : a.NoteEn, 8, Muted);
            _y += 8;
        }

        public void MapAndFacts()
        {
            const float box = 250;
            Need(box + 50);
            var c = C;
            float top = _y;
            float mapX = rtl ? PageW - Margin - box : Margin;

            using var nd = SKBitmap.Decode(r.NdviPng);
            // Some images come without a true colour picture: draw NDVI alone over a plain frame then.
            using var tc = r.TrueColorPng.Length > 0 ? SKBitmap.Decode(r.TrueColorPng) : new SKBitmap(nd.Width, nd.Height);
            float scale = Math.Min(box / tc.Width, box / tc.Height);
            var dst = SKRect.Create(mapX + (box - tc.Width * scale) / 2, top + (box - tc.Height * scale) / 2, tc.Width * scale, tc.Height * scale);
            using var frame = new SKPaint { Color = new SKColor(0xf4, 0xf7, 0xf4) };
            c.DrawRect(SKRect.Create(mapX, top, box, box), frame);
            using var img = SKImage.FromBitmap(tc);
            using var ndImg = SKImage.FromBitmap(nd);
            var sampling = new SKSamplingOptions(SKFilterMode.Nearest);
            c.DrawImage(img, dst, sampling);
            using var over = new SKPaint { Color = SKColors.White.WithAlpha(230) };
            c.DrawImage(ndImg, dst, sampling, over);
            using var border = new SKPaint { Color = Line, Style = SKPaintStyle.Stroke, StrokeWidth = 1 };
            c.DrawRect(SKRect.Create(mapX, top, box, box), border);

            // Legend under the map.
            float ly = top + box + 8;
            var stops = ColorRamp.LegendStops;
            double max = stops[^1].Value;
            using var grad = new SKPaint
            {
                Shader = SKShader.CreateLinearGradient(new SKPoint(mapX, 0), new SKPoint(mapX + box, 0),
                    stops.Select(s => SKColor.Parse(s.Hex)).ToArray(), stops.Select(s => (float)(s.Value / max)).ToArray(), SKShaderTileMode.Clamp),
            };
            c.DrawRoundRect(SKRect.Create(mapX, ly, box, 8), 4, 4, grad);
            text.Draw(c, $"0 · {w.LegendLow}", mapX, ly + 20, 8, Muted, rtl: rtl);
            text.Draw(c, $"{max:0.0} · {w.LegendHigh}", mapX + box, ly + 20, 8, Muted, alignRight: true, rtl: rtl);
            text.Draw(c, w.MapCaption, rtl ? mapX + box : mapX, ly + 34, 8, Muted, alignRight: rtl, rtl: rtl);

            // Facts beside the map.
            float fx0 = rtl ? Margin : Margin + box + 20, fx1 = rtl ? PageW - Margin - box - 20 : PageW - Margin;
            var facts = new (string, string)[]
            {
                (w.ImageDate, r.Scene.Datetime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                (w.Area, $"{r.AreaHectares:0.0} ha"),
                (w.Cloud, Pct.Of(r.FieldCloudFraction)),
                (w.NdviMean, r.Ndvi.Mean.ToString("0.00", CultureInfo.InvariantCulture)),
                (w.NdviMedian, r.Ndvi.Median.ToString("0.00", CultureInfo.InvariantCulture)),
                (w.SaviMean, r.Savi.Mean.ToString("0.00", CultureInfo.InvariantCulture)),
                (w.NdmiMean, r.Ndmi is { } m ? m.Mean.ToString("0.00", CultureInfo.InvariantCulture) : "–"),
                (w.Water, r.WaterShare is { } ws ? Pct.Of(ws) : "–"),
                (w.Source, r.Scene.Source),
            };
            float fy = top + 4;
            foreach (var (label, value) in facts)
            {
                fy += 18;
                text.Draw(c, label, rtl ? fx1 : fx0, fy, 10, Muted, alignRight: rtl, rtl: rtl);
                text.Draw(c, value, rtl ? fx0 : fx1, fy, 10, Ink, bold: true, alignRight: !rtl, rtl: false);
                c.DrawLine(fx0, fy + 6, fx1, fy + 6, border);
            }
            fy += 22;
            foreach (var line in text.Wrap(r.Scene.Id, fx1 - fx0, 8))
            {
                text.Draw(c, line, rtl ? fx0 : fx0, fy, 8, Muted, rtl: false);
                fy += 11;
            }
            _y = Math.Max(ly + 44, fy) + 6;
        }

        public void Classes()
        {
            Need(30 + r.Classes.Count * 18);
            Text(w.Classes, 12, Ink, bold: true);
            var c = C;
            const float barW = 160;
            foreach (var cl in r.Classes)
            {
                _y += 16;
                string label = rtl ? cl.LabelAr : cl.LabelEn;
                using var sw = new SKPaint { Color = SKColor.Parse(cl.Color) };
                using var bg = new SKPaint { Color = new SKColor(0xee, 0xf2, 0xee) };
                float swatchX = rtl ? PageW - Margin - 10 : Margin;
                c.DrawRoundRect(SKRect.Create(swatchX, _y - 9, 10, 10), 2, 2, sw);
                text.Draw(c, label, rtl ? swatchX - 8 : swatchX + 18, _y, 10, Ink, alignRight: rtl, rtl: rtl);
                float barX = rtl ? Margin + 40 : PageW - Margin - 40 - barW;
                c.DrawRoundRect(SKRect.Create(barX, _y - 8, barW, 7), 3, 3, bg);
                c.DrawRoundRect(SKRect.Create(rtl ? barX + barW - (float)(barW * cl.Share) : barX, _y - 8, (float)(barW * cl.Share), 7), 3, 3, sw);
                text.Draw(c, Pct.Of(cl.Share), rtl ? Margin : PageW - Margin, _y, 10, Ink, alignRight: !rtl, rtl: false);
            }
            _y += 16;
        }

        public void Trend(TrendResult t, FarmSat.Core.Crops.CropPlan? crop = null)
        {
            Need(250);
            Text(w.Trend, 13, Ink, bold: true);
            var alerts = t.Alerts;
            if (alerts.Count == 0 && t.Points.Count > 0) Text(w.NoAlerts, 10, Muted);
            foreach (var a in alerts)
                Text((a.Severity == "info" ? "" : "! ") + (rtl ? a.MessageAr : a.MessageEn), 10, a.Severity == "info" ? Muted : AlertInk);
            if (t.Points.Count == 0) return;

            var classNames = HealthClasses.All.ToDictionary(k => k.Key, k => rtl ? k.LabelAr : k.LabelEn);
            Chart(t, "NDVI", 0, 1, [0.15, 0.30, 0.50],
                [classNames["bare"], classNames["weak"], classNames["moderate"], classNames["healthy"]], Green,
                p => (p.NdviMedian, p.NdviP10, p.NdviP90), ["ndvi-drop", "low-area-up", "below-peak"],
                expected: crop is null ? null : FarmSat.Core.Crops.CropCatalog.Curve(crop, t.Points[0].Date, t.Points[^1].Date, 3));
            Text(w.TrendCaption, 8, Muted);
            if (crop is not null)
                Text(rtl ? $"الخط المتقطع البرتقالي: المعدل الطبيعي التقريبي لل{crop.Crop.NameAr} في كل عمر."
                         : $"Dashed orange lines: the rough normal range for {crop.Crop.NameEn.ToLowerInvariant()} at each age.", 8, Muted);

            if (t.Points.Any(p => p.NdmiMedian is not null))
            {
                _y += 10;
                Text(w.Moisture, 11, Ink, bold: true);
                Chart(t, "NDMI", -0.4, 0.6, [0, 0.20], rtl ? ["ناشف", "فيه رطوبة", "مبلول"] : ["dry", "moist", "wet"],
                    new SKColor(0x01, 0x66, 0x5e),
                    p => p.NdmiMedian is { } m ? (m, p.NdmiP10 ?? m, p.NdmiP90 ?? m) : null, ["ndmi-drop"]);
            }

            // Open water only gets a chart when some image shows it; a flat zero line says nothing.
            double maxWater = t.Points.Max(p => p.WaterShare ?? 0);
            if (maxWater >= 0.01)
            {
                _y += 10;
                Text(w.WaterTrend, 11, Ink, bold: true);
                double top = Math.Max(0.2, Math.Ceiling(maxWater * 1.25 * 10) / 10);
                Chart(t, rtl ? "نسبة الميه" : "% water", 0, top, [0.05], rtl ? ["قليلة", "كتير"] : ["little", "a lot"],
                    new SKColor(0x21, 0x66, 0xac),
                    p => p.WaterShare is { } s ? (s, s, s) : null, ["water-up", "water-down"], edgeFormat: "0%");
            }
            Text(rtl
                ? $"من {t.From:yyyy-MM-dd} لـ {t.To:yyyy-MM-dd}: {t.Points.Count} صورة واضحة من {t.ScenesFound} تاريخ."
                : $"{t.From:yyyy-MM-dd} to {t.To:yyyy-MM-dd}: {t.Points.Count} clear images of {t.ScenesFound} dates.", 8, Muted);
        }

        /// <summary>One index over time: the median line, the middle-80% band, band names in the right margin.</summary>
        private void Chart(TrendResult t, string title, double min, double max, double[] edges, string[] bandNames, SKColor color,
            Func<TrendPoint, (double Mid, double Lo, double Hi)?> get, string[] alertKinds, string edgeFormat = "0.00",
            IReadOnlyList<FarmSat.Core.Crops.CropDay>? expected = null)
        {
            var pts = t.Points.Select(p => (p, v: get(p))).Where(x => x.v is not null).Select(x => (x.p, v: x.v!.Value)).ToList();
            if (pts.Count == 0) return;
            const float h = 130;
            Need(h + 40);
            var c = C;
            float left = Margin + 30, right = PageW - Margin - 70, top = _y + 14, bottom = top + h;
            float Y(double v) => (float)(top + (1 - (Math.Clamp(v, min, max) - min) / (max - min)) * h);
            var times = pts.Select(x => (double)x.p.Date.DayNumber).ToList();
            double t0 = times[0], t1 = times[^1];
            float X(double d) => t1 == t0 ? (left + right) / 2 : (float)(left + (d - t0) / (t1 - t0) * (right - left));

            using var grid = new SKPaint { Color = Line, StrokeWidth = 0.8f, IsAntialias = true, PathEffect = SKPathEffect.CreateDash([3, 3], 0) };
            using var axis = new SKPaint { Color = new SKColor(0xb9, 0xc4, 0xba), StrokeWidth = 0.8f };
            foreach (var e in edges)
            {
                c.DrawLine(left, Y(e), right, Y(e), grid);
                text.Draw(c, e.ToString(edgeFormat, CultureInfo.InvariantCulture), left - 4, Y(e) + 3, 7, Muted, alignRight: true, rtl: false);
            }
            c.DrawLine(left, bottom, right, bottom, axis);
            double[] bounds = [min, .. edges, max];
            for (int i = 0; i < bandNames.Length; i++)
                text.Draw(c, bandNames[i], right + 6, (Y(bounds[i]) + Y(bounds[i + 1])) / 2 + 3, 7, Muted, rtl: rtl);
            text.Draw(c, title, left, top - 4, 7, Muted, rtl: false);

            var first = new DateOnly(pts[0].p.Date.Year, pts[0].p.Date.Month, 1).AddMonths(1);
            for (var m = first; m <= pts[^1].p.Date; m = m.AddMonths(1))
            {
                string label = m.ToString("MMM", CultureInfo.InvariantCulture);
                float lw = text.Measure(label, 7, rtl: false);
                text.Draw(c, label, X(m.DayNumber) - lw / 2, bottom + 11, 7, Muted, rtl: false);
            }

            using var band = new SKPaint { Color = color.WithAlpha(40), IsAntialias = true };
            using (var pb = new SKPathBuilder())
            {
                for (int i = 0; i < pts.Count; i++)
                {
                    var pt = new SKPoint(X(times[i]), Y(pts[i].v.Hi));
                    if (i == 0) pb.MoveTo(pt); else pb.LineTo(pt);
                }
                for (int i = pts.Count - 1; i >= 0; i--) pb.LineTo(X(times[i]), Y(pts[i].v.Lo));
                pb.Close();
                using var path = pb.Detach();
                c.DrawPath(path, band);
            }
            if (expected is { Count: > 1 } && t1 > t0)
            {
                using var exp = new SKPaint { Color = new SKColor(0xd9, 0x77, 0x06), StrokeWidth = 1.2f, Style = SKPaintStyle.Stroke, IsAntialias = true,
                    PathEffect = SKPathEffect.CreateDash([4, 3], 0) };
                var inRange = expected.Where(d => d.Date.DayNumber >= t0 && d.Date.DayNumber <= t1).ToList();
                foreach (var edge in new Func<FarmSat.Core.Crops.CropDay, double>[] { d => d.NdviLow, d => d.NdviHigh })
                {
                    if (inRange.Count < 2) break;
                    using var eb = new SKPathBuilder();
                    for (int i = 0; i < inRange.Count; i++)
                    {
                        var pt = new SKPoint(X(inRange[i].Date.DayNumber), Y(edge(inRange[i])));
                        if (i == 0) eb.MoveTo(pt); else eb.LineTo(pt);
                    }
                    using var ep = eb.Detach();
                    c.DrawPath(ep, exp);
                }
            }
            using var linePaint = new SKPaint { Color = color, StrokeWidth = 1.8f, Style = SKPaintStyle.Stroke, IsAntialias = true, StrokeJoin = SKStrokeJoin.Round };
            using (var lb = new SKPathBuilder())
            {
                for (int i = 0; i < pts.Count; i++)
                {
                    var pt = new SKPoint(X(times[i]), Y(pts[i].v.Mid));
                    if (i == 0) lb.MoveTo(pt); else lb.LineTo(pt);
                }
                using var line = lb.Detach();
                c.DrawPath(line, linePaint);
            }

            var alertDates = t.Alerts.Where(a => a.Severity != "info" && alertKinds.Contains(a.Kind)).Select(a => a.Date).ToHashSet();
            using var dot = new SKPaint { Color = color, IsAntialias = true };
            using var alertDot = new SKPaint { Color = new SKColor(0xc2, 0x41, 0x0c), IsAntialias = true };
            using var ring = new SKPaint { Color = SKColors.White, IsAntialias = true };
            for (int i = 0; i < pts.Count; i++)
            {
                bool alert = alertDates.Contains(pts[i].p.Date);
                var pt = new SKPoint(X(times[i]), Y(pts[i].v.Mid));
                c.DrawCircle(pt, alert ? 4.2f : 3f, ring);
                c.DrawCircle(pt, alert ? 3.2f : 2.2f, alert ? alertDot : dot);
            }
            _y = bottom + 18;
        }

        public void Finish()
        {
            _ = C;
            Footer();
            doc.EndPage();
        }

        private void Footer()
        {
            var c = _c!;
            using var p = new SKPaint { Color = Line, StrokeWidth = 0.8f };
            float fy = PageH - Margin + 6;
            c.DrawLine(Margin, fy - 12, PageW - Margin, fy - 12, p);
            text.Draw(c, ReportWriter.AttributionFor(r), Margin, fy, 8, Muted, rtl: false);
            string made = $"{w.Generated} · {DateTime.UtcNow:yyyy-MM-dd} · {w.Page} {_page}";
            text.Draw(c, made, PageW - Margin, fy, 8, Muted, alignRight: true, rtl: rtl);
        }
    }
}
