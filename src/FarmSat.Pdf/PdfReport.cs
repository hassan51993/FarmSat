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
        string SaviMean, string NdmiMean, string Source, string Classes, string MapCaption, string LegendLow, string LegendHigh,
        string Trend, string TrendCaption, string Moisture, string NoAlerts, string Alerts, string Generated, string Page);

    private static readonly Words Ar = new("تقرير حالة الزرع", "الأرض", "المساحة", "تاريخ الصورة", "سحاب فوق الأرض",
        "متوسط NDVI", "وسيط NDVI", "متوسط SAVI", "رطوبة الزرع (NDMI)", "المصدر", "توزيع الأرض", "الأرض ملونة حسب NDVI",
        "رمل", "زرع كثيف", "صحة الزرع على مدار الوقت", "متوسط NDVI لكل صورة واضحة، والمساحة الخضرا الفاتحة هي نص الأرض اللي في النص (80%)",
        "رطوبة الزرع (NDMI) على مدار الوقت",
        "مفيش تنبيهات.", "تنبيهات", "اتعمل بـ FarmSat", "صفحة");

    private static readonly Words En = new("Crop health report", "Field", "Area", "Image date", "Cloud over the field",
        "NDVI mean", "NDVI median", "SAVI mean", "Moisture (NDMI)", "Source", "How the field splits", "The field coloured by NDVI",
        "sand", "dense crop", "Crop health over time", "Median NDVI for each clear image; the light band is the middle 80% of the field",
        "Crop moisture (NDMI) over time",
        "No health alerts.", "Alerts", "Made with FarmSat", "Page");

    public static byte[] Render(AnalysisResult r, TrendResult? trend = null, string lang = "ar")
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
            page.MapAndFacts();
            page.Classes();
            if (trend is not null) page.Trend(trend);
            page.Finish();
            doc.Close();
        }
        return ms.ToArray();
    }

    private sealed class PageWriter(SKDocument doc, BidiText text, bool rtl, Words w, AnalysisResult r)
    {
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

        private void Text(string s, float size, SKColor color, bool bold = false, float indent = 0)
        {
            foreach (var line in text.Wrap(s, Width - indent, size, bold))
            {
                Need(size * 1.6f);
                _y += size * 1.35f;
                text.Draw(C, line, rtl ? StartX - indent : StartX + indent, _y, size, color, bold, alignRight: rtl, rtl: rtl);
                _y += size * 0.25f;
            }
        }

        public void Header()
        {
            Need(90);
            var c = C;
            using var bar = new SKPaint { Color = Green };
            c.DrawRect(0, 0, PageW, 6, bar);
            _y += 22;
            text.Draw(c, "FarmSat", rtl ? Margin : PageW - Margin, _y, 13, Green, bold: true, alignRight: !rtl, rtl: false);
            text.Draw(c, w.Title, StartX, _y, 20, Ink, bold: true, alignRight: rtl, rtl: rtl);
            _y += 22;
            text.Draw(c, $"{w.Field}: {r.FieldName}", StartX, _y, 11, Muted, alignRight: rtl, rtl: rtl);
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

        public void MapAndFacts()
        {
            const float box = 250;
            Need(box + 50);
            var c = C;
            float top = _y;
            float mapX = rtl ? PageW - Margin - box : Margin;

            using var tc = SKBitmap.Decode(r.TrueColorPng);
            using var nd = SKBitmap.Decode(r.NdviPng);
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

        public void Trend(TrendResult t)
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
                p => (p.NdviMedian, p.NdviP10, p.NdviP90), ["ndvi-drop", "low-area-up", "below-peak"]);
            Text(w.TrendCaption, 8, Muted);

            if (t.Points.Any(p => p.NdmiMedian is not null))
            {
                _y += 10;
                Text(w.Moisture, 11, Ink, bold: true);
                Chart(t, "NDMI", -0.4, 0.6, [0, 0.20], rtl ? ["ناشف", "فيه رطوبة", "مبلول"] : ["dry", "moist", "wet"],
                    new SKColor(0x01, 0x66, 0x5e),
                    p => p.NdmiMedian is { } m ? (m, p.NdmiP10 ?? m, p.NdmiP90 ?? m) : null, ["ndmi-drop"]);
            }
            Text(rtl
                ? $"من {t.From:yyyy-MM-dd} لـ {t.To:yyyy-MM-dd}: {t.Points.Count} صورة واضحة من {t.ScenesFound} تاريخ."
                : $"{t.From:yyyy-MM-dd} to {t.To:yyyy-MM-dd}: {t.Points.Count} clear images of {t.ScenesFound} dates.", 8, Muted);
        }

        /// <summary>One index over time: the median line, the middle-80% band, band names in the right margin.</summary>
        private void Chart(TrendResult t, string title, double min, double max, double[] edges, string[] bandNames, SKColor color,
            Func<TrendPoint, (double Mid, double Lo, double Hi)?> get, string[] alertKinds)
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
                text.Draw(c, e.ToString("0.00", CultureInfo.InvariantCulture), left - 4, Y(e) + 3, 7, Muted, alignRight: true, rtl: false);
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
