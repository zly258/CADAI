using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.IO;
using System.Globalization;
using Autodesk.AutoCAD.ApplicationServices;
using Autodesk.AutoCAD.DatabaseServices;
using Autodesk.AutoCAD.EditorInput;
using Autodesk.AutoCAD.Geometry;
using Autodesk.AutoCAD.PlottingServices;
using PlotType = Autodesk.AutoCAD.DatabaseServices.PlotType;
using CadAI.Mcp.AutoCAD.Core;

namespace CadAI.Mcp.AutoCAD.Services
{
    /// <summary>
    /// 发布 / 对比 / 表格 / 外部参照服务：
    ///   · cad_layout_set_plot_config —— 活动图批量改布局页面设置（设备/纸张/样式/打印范围）
    ///   · cad_batch_export_pdf —— 多文件批量出 PDF（侧数据库，不打开文档）
    ///   · cad_compare_drawings —— 两版 DWG 实体级 diff（新增/删除/改动的文字与实体清单）
    ///   · cad_table_read / cad_table_write —— AutoCAD Table 结构化读写（材料表明细自动填）
    ///   · cad_xref_list / cad_xref_update —— 外部参照清单 / 重路径 / 重新加载 / 卸载
    /// 批量 PDF 与 diff 复用侧数据库骨架（见 BatchService 的设计注释）；
    /// 表格与 xref 需要命名空间级上下文（活动文档），走普通前台工具。
    /// </summary>
    internal static class PublishService
    {
        public static void Register(CadToolRegistry registry)
        {
            registry.Register("cad_layout_set_plot_config", HandleSetPlotConfig,
                CadSchema.Function("cad_layout_set_plot_config",
                    "Set the page setup of one or ALL layouts of the ACTIVE drawing: plot device, canonical media (paper size), plot style table, drawing orientation and plot area.",
                    CadSchema.Obj(
                        CadSchema.Str("layout", "Layout name to update. Empty = ALL layouts."),
                        CadSchema.Str("device", "Plot device PC3, e.g. 'DWG To PDF.pc3'. Empty = keep."),
                        CadSchema.Str("media", "Canonical media name, e.g. 'ISO_full_bleed_A3_(420_x_297_MM)'. Empty = keep."),
                        CadSchema.Str("plot_style", "Plot style table (CTB), e.g. 'monochrome.ctb'. Empty = keep."),
                        CadSchema.Str("orientation", "portrait / landscape. Empty = keep."),
                        CadSchema.Str("units", "mm / inches for the paper size. Empty = keep."),
                        CadSchema.Str("plot_area", "Plot area: layout / extents / window / display. Empty = keep."),
                        CadSchema.Num("min_x", "Window plot lower-left X (plot_area='window')."),
                        CadSchema.Num("min_y", "Window plot lower-left Y."),
                        CadSchema.Num("max_x", "Window plot upper-right X."),
                        CadSchema.Num("max_y", "Window plot upper-right Y."),
                        CadSchema.Str("plot_scale", "Plot scale: 'fit' or '1:100'. Empty = keep."),
                        CadSchema.Num("offset_x", "Plot origin X offset. Empty = keep."),
                        CadSchema.Num("offset_y", "Plot origin Y offset. Empty = keep."),
                        CadSchema.Bool("centered", "Center the plot on the paper."))));

            registry.RegisterBackground("cad_batch_export_pdf", HandleBatchExportPdf,
                CadSchema.Function("cad_batch_export_pdf",
                    "FAST MODE: plot MULTIPLE DWG files to PDF WITHOUT opening them (side databases). Each DWG is plotted per its saved layout page setups.",
                    CadSchema.Obj(
                        CadSchema.Arr("file_paths", "Absolute paths of DWG files to plot.", "string", true),
                        CadSchema.Str("output_dir", "Optional output directory. Default: same folder as each DWG."),
                        CadSchema.Str("device", "Optional plot device PC3. Default 'DWG To PDF.pc3'."),
                        CadSchema.Str("media", "Optional canonical media name override. Empty = per-layout saved media."),
                        CadSchema.Bool("overwrite", "Replace existing PDF only when approved. Default false."))));

            registry.RegisterBackground("cad_compare_drawings", HandleCompareDrawings,
                CadSchema.Function("cad_compare_drawings",
                    "FAST MODE: entity-level diff of two DWG files WITHOUT opening them. Compares ModelSpace entities keyed by Handle; reports added / removed entities and changed texts (old vs new). Read-only.",
                    CadSchema.Obj(
                        CadSchema.Str("old_file", "Absolute path of the baseline DWG.", true),
                        CadSchema.Str("new_file", "Absolute path of the revised DWG.", true),
                        CadSchema.Bool("text_only", "true (default false) = only compare text entities (DBText/MText), which is the common 'what changed in the notes' case."),
                        CadSchema.Int("limit", "Max entries per category, default 100, cap 1000."))));

            registry.Register("cad_table_list", HandleTableList,
                CadSchema.Function("cad_table_list",
                    "List AutoCAD Table entities (e.g. material lists / BOM tables) in the active drawing with their position and dimensions.",
                    CadSchema.Obj()));

            registry.Register("cad_table_read", HandleTableRead,
                CadSchema.Function("cad_table_read",
                    "Read an AutoCAD Table as structured rows and columns of cell strings.",
                    CadSchema.Obj(
                        CadSchema.Str("handle", "Hex handle of the Table entity (from cad_table_list).", true))));

            registry.Register("cad_table_write", HandleTableWrite,
                CadSchema.Function("cad_table_write",
                    "Write cell strings into an AutoCAD Table (fill material-list rows etc). Only existing cells are written; row/col indexes are 0-based and (0,0) is usually the header.",
                    CadSchema.Obj(
                        CadSchema.Str("handle", "Hex handle of the Table entity.", true),
                        CadSchema.Arr("cells", "Array of {row, col, text} cells to write.", "object", true))));

            registry.Register("cad_xref_list", HandleXrefList,
                CadSchema.Function("cad_xref_list",
                    "List external references (xrefs) of the active drawing: name, path, attach method and load status.",
                    CadSchema.Obj()));

            registry.Register("cad_xref_update", HandleXrefUpdate,
                CadSchema.Function("cad_xref_update",
                    "Update an xref: repoint its found path (repairs broken references), or unload/reload/reattach it.",
                    CadSchema.Obj(
                        CadSchema.Str("name", "Xref block name (from cad_xref_list).", true),
                        CadSchema.Str("new_path", "Optional new absolute DWG path (repoints and reloads)."),
                        CadSchema.Str("action", "Optional action: reload / unload / reload_all. Default reload."))));

            registry.Register("cad_batch_plot_frames", HandleBatchPlotFrames,
                CadSchema.Function("cad_batch_plot_frames",
                    "Batch-plot MULTIPLE title-block frames in Model space to PDF, ONE FILE PER FRAME. "
                    + "Auto-detects frame blocks / closed rectangular frames and reads the sheet number from block attributes "
                    + "or nearby text. Paper size adapts to each frame's real size (portrait A3 stays portrait, extended sizes preserved). "
                    + "Run with dry_run=true first to review the detected frame list before plotting.",
                    CadSchema.Obj(
                        CadSchema.Arr("frame_handles", "Explicit hex handles of frame boundary entities (blocks or closed polylines). Optional; default = auto-detect.", "string", false),
                        CadSchema.Bool("auto_detect", "Auto-detect frames when frame_handles is empty. Default true."),
                        CadSchema.Str("layer", "Optional: only auto-detect frames on this layer (e.g. 'FRAME_LAYER'). Empty = all layers."),
                        CadSchema.Str("output_dir", "Optional output directory. Default: workspace Exports\\Frames."),
                        CadSchema.Str("device", "Optional plot device PC3. Default 'DWG To PDF.pc3'."),
                        CadSchema.Arr("name_attribute_tags", "Block attribute tags tried (in order) for the sheet number. Default: 图号, DWG_NO, DRAWING_NO, SHEET_NO.", "string", false),
                        CadSchema.Bool("dry_run", "true = only detect frames and report the list; no PDF is produced. Default false."))));
        }

        // ==================================================================== 页面设置

        private static McpExecutionResult HandleSetPlotConfig(string argsJson, Document doc, Transaction tr)
        {
            var args = CadJson.Deserialize(argsJson);
            string layoutName = CadJson.GetString(args, "layout");
            string device = CadJson.GetString(args, "device");
            string media = CadJson.GetString(args, "media");
            string plotStyle = CadJson.GetString(args, "plot_style");
            string orientation = CadJson.GetString(args, "orientation");
            string units = CadJson.GetString(args, "units");
            string plotArea = CadJson.GetString(args, "plot_area");
            string plotScale = CadJson.GetString(args, "plot_scale");
            bool hasOffset = args.ContainsKey("offset_x") || args.ContainsKey("offset_y");
            bool hasCentered = args.ContainsKey("centered");

            if (device.Length == 0 && media.Length == 0 && plotStyle.Length == 0 && orientation.Length == 0
                && units.Length == 0 && plotArea.Length == 0 && plotScale.Length == 0 && !hasOffset && !hasCentered)
                return Fail("cad_layout_set_plot_config",
                    "Pass at least one of device / media / plot_style / orientation / units / plot_area / plot_scale / offset / centered.");

            var validator = PlotSettingsValidator.Current;
            var db = doc.Database;
            var dict = (DBDictionary)tr.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);

            var updated = new List<string>();
            var errors = new List<string>();
            foreach (System.Collections.DictionaryEntry entry in dict)
            {
                var layout = (Layout)tr.GetObject((ObjectId)entry.Value, OpenMode.ForWrite);
                if (layoutName.Length > 0 && !string.Equals(layout.LayoutName, layoutName, StringComparison.OrdinalIgnoreCase))
                    continue;

                try
                {
                    if (device.Length > 0)
                    {
                        ApplyPlotDevice(validator, layout, device);
                        if (media.Length > 0)
                            ApplyCanonicalMedia(validator, layout, media, device);
                    }
                    else if (media.Length > 0)
                    {
                        ApplyCanonicalMedia(validator, layout, media, null);
                    }
                    if (plotStyle.Length > 0)
                    {
                        try { validator.SetCurrentStyleSheet(layout, plotStyle); } catch { }
                    }
                    if (orientation.Length > 0)
                    {
                        try { SetOrientation(validator, layout, orientation); } catch { }
                    }
                    if (units.Length > 0)
                    {
                        try
                        {
                            validator.SetPlotPaperUnits(layout, string.Equals(units, "inches", StringComparison.OrdinalIgnoreCase)
                                ? PlotPaperUnit.Inches : PlotPaperUnit.Millimeters);
                        }
                        catch { }
                    }

                    if (plotArea.Length > 0)
                    {
                        string area = plotArea.Trim().ToLowerInvariant();
                        if (area == "extents")
                        {
                            validator.SetPlotType(layout, PlotType.Extents);
                        }
                        else if (area == "window")
                        {
                            double minX = CadJson.GetDouble(args, "min_x", double.NaN);
                            double minY = CadJson.GetDouble(args, "min_y", double.NaN);
                            double maxX = CadJson.GetDouble(args, "max_x", double.NaN);
                            double maxY = CadJson.GetDouble(args, "max_y", double.NaN);
                            if (double.IsNaN(minX) || double.IsNaN(minY) || double.IsNaN(maxX) || double.IsNaN(maxY))
                                throw new InvalidOperationException("plot_area='window' 需要 min_x, min_y, max_x, max_y。");
                            if (minX > maxX) { double tmp = minX; minX = maxX; maxX = tmp; }
                            if (minY > maxY) { double tmp = minY; minY = maxY; maxY = tmp; }
                            try
                            {
                                validator.SetPlotWindowArea(layout, new Extents2d(minX, minY, maxX, maxY));
                                validator.SetPlotType(layout, PlotType.Window);
                            }
                            catch
                            {
                                validator.SetPlotType(layout, PlotType.Window);
                                validator.SetPlotWindowArea(layout, new Extents2d(minX, minY, maxX, maxY));
                            }
                        }
                        else if (area == "display")
                        {
                            validator.SetPlotType(layout, PlotType.Display);
                        }
                        else
                        {
                            validator.SetPlotType(layout, PlotType.Layout);
                        }
                    }

                    if (plotScale.Length > 0)
                    {
                        if (string.Equals(plotScale.Trim(), "fit", StringComparison.OrdinalIgnoreCase))
                        {
                            validator.SetUseStandardScale(layout, true);
                            validator.SetStdScaleType(layout, StdScaleType.ScaleToFit);
                        }
                        else
                        {
                            string[] parts = plotScale.Split(new[] { ':', '=' }, 2);
                            double num, den;
                            if (parts.Length != 2
                                || !double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out num)
                                || !double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out den)
                                || num <= 0 || den <= 0)
                            {
                                throw new InvalidOperationException("plot_scale 需要 'fit' 或 '1:100' 形式。");
                            }
                            validator.SetUseStandardScale(layout, false);
                            validator.SetCustomPrintScale(layout, new CustomScale(num, den));
                        }
                    }

                    if (hasOffset)
                    {
                        try
                        {
                            validator.SetPlotOrigin(layout, new Point2d(
                                CadJson.GetDouble(args, "offset_x", 0.0),
                                CadJson.GetDouble(args, "offset_y", 0.0)));
                        }
                        catch { }
                    }
                    if (hasCentered)
                    {
                        try
                        {
                            if (layout.PlotType != PlotType.Layout)
                                validator.SetPlotCentered(layout, CadJson.GetBool(args, "centered", false));
                        }
                        catch { }
                    }

                    updated.Add(layout.LayoutName);
                }
                catch (Exception ex)
                {
                    errors.Add(layout.LayoutName + ": " + ex.Message);
                }

                // 指定了具体布局就只改它
                if (layoutName.Length > 0) break;
            }

            if (layoutName.Length > 0 && updated.Count == 0 && errors.Count == 0)
                return Fail("cad_layout_set_plot_config", "布局不存在: " + layoutName);

            var data = new Dictionary<string, object>
            {
                ["ok"] = errors.Count == 0,
                ["updated"] = updated,
                ["errors"] = errors
            };
            return new McpExecutionResult { ToolName = "cad_layout_set_plot_config", Json = CadJson.Serialize(data), MutatesDrawing = true };
        }

        private static void SetOrientation(PlotSettingsValidator validator, Layout layout, string orientation)
        {
            bool landscape = string.Equals(orientation, "landscape", StringComparison.OrdinalIgnoreCase);
            validator.SetPlotRotation(layout, landscape ? PlotRotation.Degrees000 : PlotRotation.Degrees090);
        }

        /// <summary>
        /// 挂打印设备。设备名写错时先给出"可用设备清单"，而不是让
        /// SetPlotConfigurationName 抛一个只有 eInvalidInput 的裸错误。
        /// </summary>
        private static void ApplyPlotDevice(PlotSettingsValidator validator, Layout layout, string device)
        {
            StringCollection devices = validator.GetPlotDeviceList();
            string matched = MatchPlotDevice(devices, device);
            if (matched == null)
                throw new InvalidOperationException(
                    $"打印设备 '{device}' 不存在。可用设备（部分）：{DescribeList(devices, 12)}");

            validator.SetPlotConfigurationName(layout, matched, null);
            validator.RefreshLists(layout);
        }

        /// <summary>
        /// 纸张名对齐到设备的 canonical 名称。
        ///
        /// 为什么不能直接用用户/模型给的字符串：PC3 的 canonical 名对大小写、空格、下划线、
        /// 小数位都敏感（例如 '420_x_297_MM' 与 '420.00_x_297.00_MM' 是两个名字）。
        /// 旧实现直接 SetPlotConfigurationName(device, media)，名字对不上就抛 eInvalidInput，
        /// 而工具只回一句"未指定的错误"——2026-10-23 自测里 media 参数就是这么失败的。
        /// 现在的顺序：精确匹配 → 归一化匹配 → 按名称里的尺寸挑最接近纸张 → 报错并列出可用纸张。
        /// </summary>
        private static void ApplyCanonicalMedia(PlotSettingsValidator validator, Layout layout, string media, string device)
        {
            StringCollection names = validator.GetCanonicalMediaNameList(layout);
            string canonical = MatchMediaName(names, media);
            if (canonical != null)
            {
                validator.SetCanonicalMediaName(layout, canonical);
                return;
            }

            double width, height;
            PlotPaperUnit unit;
            if (TryParseMediaSize(media, out width, out height, out unit))
            {
                // allowNonStandardSizes 必须为 false：栅格设备（如 PublishToWeb PNG.pc3）
                // 要求它按任意像素另开纸张时会抛 eInvalidInput。
                validator.SetClosestMediaName(layout, width, height, unit, false);
                return;
            }

            throw new InvalidOperationException(
                $"纸张 '{media}' 不在设备 '{(string.IsNullOrEmpty(device) ? layout.PlotConfigurationName : device)}' 的可用列表里。"
                + $"可用纸张（部分）：{DescribeList(names, 12)}");
        }

        private static string MatchPlotDevice(StringCollection devices, string device)
        {
            if (devices == null || string.IsNullOrWhiteSpace(device)) return null;
            string wanted = device.Trim();
            foreach (string candidate in devices)
            {
                if (string.Equals(candidate, wanted, StringComparison.OrdinalIgnoreCase)) return candidate;
            }
            string wantedFile = Path.GetFileName(wanted);
            foreach (string candidate in devices)
            {
                if (string.Equals(Path.GetFileName(candidate), wantedFile, StringComparison.OrdinalIgnoreCase)) return candidate;
            }
            return null;
        }

        internal static string MatchMediaName(StringCollection names, string media)
        {
            if (names == null || string.IsNullOrWhiteSpace(media)) return null;
            string wanted = media.Trim();
            foreach (string candidate in names)
            {
                if (string.Equals(candidate, wanted, StringComparison.OrdinalIgnoreCase)) return candidate;
            }

            string wantedKey = MediaKey(wanted);
            foreach (string candidate in names)
            {
                if (MediaKey(candidate) == wantedKey) return candidate;
            }
            return null;
        }

        /// <summary>去掉大小写与所有非字母数字字符，'A3_(420_x_297_MM)' 与 'A3 (420.00 x 297.00 mm)' 等价。</summary>
        private static string MediaKey(string value)
        {
            if (string.IsNullOrEmpty(value)) return string.Empty;
            var builder = new System.Text.StringBuilder(value.Length);
            foreach (char character in value)
            {
                if (char.IsLetterOrDigit(character)) builder.Append(char.ToLowerInvariant(character));
            }
            return builder.ToString();
        }

        /// <summary>从纸张名里取尺寸，如 'A3_(420_x_297_MM)' → 420×297 mm。</summary>
        private static bool TryParseMediaSize(string media, out double width, out double height, out PlotPaperUnit unit)
        {
            width = 0;
            height = 0;
            unit = PlotPaperUnit.Millimeters;
            if (string.IsNullOrWhiteSpace(media)) return false;

            System.Text.RegularExpressions.MatchCollection numbers =
                System.Text.RegularExpressions.Regex.Matches(media, @"\d+(?:\.\d+)?");
            if (numbers.Count < 2) return false;

            double first, second;
            if (!double.TryParse(numbers[0].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out first)) return false;
            if (!double.TryParse(numbers[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out second)) return false;
            if (first <= 0 || second <= 0) return false;

            if (media.IndexOf("inch", StringComparison.OrdinalIgnoreCase) >= 0
                || media.IndexOf("\"", StringComparison.Ordinal) >= 0)
                unit = PlotPaperUnit.Inches;

            width = Math.Max(first, second);
            height = Math.Min(first, second);
            return true;
        }

        private static string DescribeList(StringCollection values, int limit)
        {
            if (values == null || values.Count == 0) return "（空）";
            var list = new List<string>();
            foreach (string value in values)
            {
                if (string.IsNullOrWhiteSpace(value)) continue;
                list.Add(value);
                if (list.Count >= limit) break;
            }
            return list.Count == 0 ? "（空）" : string.Join(", ", list);
        }

        // ==================================================================== 批量 PDF

        /// <summary>多文件出 PDF：侧数据库逐个出，不打开文档。单文件失败不中断。</summary>
        private static McpExecutionResult HandleBatchExportPdf(string argsJson)
        {
            var args = CadJson.Deserialize(argsJson);
            var files = GetStringList(args, "file_paths");
            if (files.Count == 0)
                return Fail("cad_batch_export_pdf", "file_paths array is required.");
            string outputDir = CadJson.GetString(args, "output_dir");
            string device = CadJson.GetString(args, "device", "DWG To PDF.pc3");

            var results = new List<object>();
            foreach (string raw in files)
            {
                string filePath = Environment.ExpandEnvironmentVariables(raw ?? string.Empty).Trim();
                var item = new Dictionary<string, object> { ["file"] = filePath };
                try
                {
                    if (!File.Exists(filePath)) { item["ok"] = false; item["error"] = "文件不存在"; results.Add(item); continue; }

                    string targetDir = outputDir.Length > 0 ? outputDir : Path.GetDirectoryName(filePath);
                    string pdfPath = Path.Combine(targetDir, Path.GetFileNameWithoutExtension(filePath) + ".pdf");
                    string outputError = CadSafetyPolicy.ValidateOutputPath(ref pdfPath, ".pdf", CadJson.GetBool(args, "overwrite", false));
                    if (outputError != null) throw new InvalidOperationException(outputError);
                    Directory.CreateDirectory(targetDir);

                    int pages = PlotSideDatabase(filePath, pdfPath, device);
                    var info = new FileInfo(pdfPath);
                    item["ok"] = info.Exists;
                    item["pdf"] = pdfPath;
                    item["pages"] = pages;
                    if (!info.Exists) item["error"] = "出图流程结束但 PDF 未生成（布局可能没有可打印内容）";
                    else item["bytes"] = info.Length;
                }
                catch (Exception ex) { item["ok"] = false; item["error"] = ex.Message; }
                results.Add(item);
            }

            var data = new Dictionary<string, object> { ["ok"] = true, ["fileCount"] = results.Count, ["results"] = results };
            return new McpExecutionResult { ToolName = "cad_batch_export_pdf", Json = CadJson.Serialize(data), MutatesDrawing = false };
        }

        /// <summary>
        /// 侧数据库出图：逐布局用 PlotEngine 打印。
        /// 侧数据库没有 Document/MediaBrowser，页面设置直接从每个 Layout 的保存值取
        /// （PlotSettingsValidator 接受独立的 PlotSettings 对象，不要求活动文档）。
        /// 返回成功打印的页数。
        /// </summary>
        private static int PlotSideDatabase(string dwgPath, string pdfPath, string device)
        {
            int pages = 0;
            using (var db = new Database(false, true))
            {
                db.ReadDwgFile(dwgPath, FileShare.Read, true, null);
                db.CloseInput(true);

                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var dict = (DBDictionary)tr.GetObject(db.LayoutDictionaryId, OpenMode.ForRead);
                    var validator = PlotSettingsValidator.Current;

                    using (var engine = PlotFactory.CreatePublishEngine())
                    {
                        // 多页合并进一份 PDF：第一页 BeginDocument(establish)，其后 EndDocument(false) 保持打开
                        bool docStarted = false;
                        foreach (System.Collections.DictionaryEntry entry in dict)
                        {
                            var layout = (Layout)tr.GetObject((ObjectId)entry.Value, OpenMode.ForRead);

                            using (var settings = new PlotSettings(layout.ModelType))
                            using (var plotInfo = new PlotInfo())
                            using (var pageInfo = new PlotPageInfo())
                            using (var infoValidator = new PlotInfoValidator())
                            {
                                settings.CopyFrom(layout);
                                if (device.Length > 0)
                                {
                                    string media = layout.CanonicalMediaName;
                                    if (media.Length > 0 && CommandService.Contains(validator.GetCanonicalMediaNameList(settings), media))
                                        validator.SetPlotConfigurationName(settings, device, media);
                                    else
                                    {
                                        validator.SetPlotConfigurationName(settings, device, null);
                                        validator.RefreshLists(settings);
                                        if (!layout.ModelType)
                                        {
                                            var paper = layout.PlotPaperSize;
                                            validator.SetClosestMediaName(settings, paper.X, paper.Y, layout.PlotPaperUnits, true);
                                        }
                                    }
                                }

                                validator.SetPlotType(settings, Autodesk.AutoCAD.DatabaseServices.PlotType.Layout);
                                validator.SetUseStandardScale(settings, true);
                                validator.SetStdScaleType(settings, StdScaleType.ScaleToFit);
                                validator.SetPlotCentered(settings, true);

                                plotInfo.Layout = layout.ObjectId;
                                plotInfo.OverrideSettings = settings;
                                infoValidator.MediaMatchingPolicy = MatchingPolicy.MatchEnabled;
                                infoValidator.Validate(plotInfo);

                                if (!docStarted)
                                {
                                    engine.BeginPlot(null, null);
                                    engine.BeginDocument(plotInfo, Path.GetFileName(dwgPath), null, 1, false, pdfPath);
                                    docStarted = true;
                                }
                                engine.BeginPage(pageInfo, plotInfo, true, null);
                                engine.BeginGenerateGraphics(null);
                                engine.EndGenerateGraphics(null);
                                engine.EndPage(null);
                                pages++;
                            }
                        }
                        if (docStarted)
                        {
                            engine.EndDocument(null);
                            engine.EndPlot(null);
                        }
                    }
                    tr.Commit();
                }
            }
            return pages;
        }

        // ==================================================================== 图纸对比

        /// <summary>两版 DWG 实体级 diff：按 Handle 对齐，报告新增/删除/文字改动。</summary>
        private static McpExecutionResult HandleCompareDrawings(string argsJson)
        {
            var args = CadJson.Deserialize(argsJson);
            string oldFile = Environment.ExpandEnvironmentVariables(CadJson.GetString(args, "old_file")).Trim();
            string newFile = Environment.ExpandEnvironmentVariables(CadJson.GetString(args, "new_file")).Trim();
            bool textOnly = CadJson.GetBool(args, "text_only", false);
            int limit = Math.Max(1, Math.Min(1000, CadJson.GetInt(args, "limit", 100)));

            if (!File.Exists(oldFile)) return Fail("cad_compare_drawings", "old_file 不存在: " + oldFile);
            if (!File.Exists(newFile)) return Fail("cad_compare_drawings", "new_file 不存在: " + newFile);
            if (string.Equals(Path.GetFullPath(oldFile), Path.GetFullPath(newFile), StringComparison.OrdinalIgnoreCase))
                return Fail("cad_compare_drawings", "old_file 与 new_file 是同一个文件。");

            var oldEntities = Snapshot(oldFile, textOnly);
            var newEntities = Snapshot(newFile, textOnly);

            var added = new List<object>();
            var removed = new List<object>();
            var changed = new List<object>();

            foreach (var pair in oldEntities)
            {
                EntitySnapshot oldE = pair.Value;
                if (!newEntities.TryGetValue(pair.Key, out EntitySnapshot newE))
                {
                    if (removed.Count < limit)
                        removed.Add(oldE.ToSummary("removed"));
                    continue;
                }
                // 同 Handle：比内容（文字变了、图层变了、几何变了）
                string diff = oldE.DiffAgainst(newE);
                if (diff != null && changed.Count < limit)
                {
                    var item = oldE.ToSummary("changed");
                    item["changes"] = diff;
                    item["oldText"] = oldE.Text;
                    item["newText"] = newE.Text;
                    changed.Add(item);
                }
            }
            foreach (var pair in newEntities)
            {
                if (!oldEntities.ContainsKey(pair.Key) && added.Count < limit)
                    added.Add(pair.Value.ToSummary("added"));
            }

            var data = new Dictionary<string, object>
            {
                ["ok"] = true,
                ["oldFile"] = oldFile,
                ["newFile"] = newFile,
                ["oldEntityCount"] = oldEntities.Count,
                ["newEntityCount"] = newEntities.Count,
                ["addedCount"] = added.Count,
                ["removedCount"] = removed.Count,
                ["changedCount"] = changed.Count,
                ["added"] = added,
                ["removed"] = removed,
                ["changed"] = changed
            };
            return new McpExecutionResult { ToolName = "cad_compare_drawings", Json = CadJson.Serialize(data), MutatesDrawing = false };
        }

        /// <summary>侧数据库快照：模型空间实体的 Handle → 内容摘要。</summary>
        private static Dictionary<string, EntitySnapshot> Snapshot(string dwgPath, bool textOnly)
        {
            var map = new Dictionary<string, EntitySnapshot>();
            using (var db = new Database(false, true))
            {
                db.ReadDwgFile(dwgPath, FileShare.Read, true, null);
                db.CloseInput(true);
                using (var tr = db.TransactionManager.StartTransaction())
                {
                    var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                    var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                    foreach (ObjectId id in ms)
                    {
                        if (!(tr.GetObject(id, OpenMode.ForRead) is Entity ent)) continue;
                        string type = ent.GetType().Name;
                        if (textOnly && !(ent is DBText) && !(ent is MText)) continue;
                        map[ent.Handle.ToString()] = EntitySnapshot.Capture(ent, type);
                    }
                    tr.Commit();
                }
            }
            return map;
        }

        /// <summary>对比用的实体内容摘要（可序列化，两个库各留一份再比）。</summary>
        private sealed class EntitySnapshot
        {
            public string Handle;
            public string Type;
            public string Layer;
            public string Text;
            public double[] Bounds;

            public static EntitySnapshot Capture(Entity ent, string type)
            {
                var s = new EntitySnapshot
                {
                    Handle = ent.Handle.ToString(),
                    Type = type,
                    Layer = ent.Layer,
                    Text = ent is DBText dt ? dt.TextString : ent is MText mt ? mt.Text : null
                };
                try
                {
                    var e = ent.GeometricExtents;
                    s.Bounds = new[] { Math.Round(e.MinPoint.X, 2), Math.Round(e.MinPoint.Y, 2), Math.Round(e.MaxPoint.X, 2), Math.Round(e.MaxPoint.Y, 2) };
                }
                catch { }
                return s;
            }

            /// <summary>与新版对比；无实质变化返回 null，有变化返回人读的描述。</summary>
            public string DiffAgainst(EntitySnapshot other)
            {
                var parts = new List<string>();
                if (!string.Equals(Layer, other.Layer, StringComparison.OrdinalIgnoreCase))
                    parts.Add("图层 " + Layer + "→" + other.Layer);
                if (!string.Equals(Text, other.Text, StringComparison.Ordinal))
                    parts.Add("文字变更");
                if (Bounds != null && other.Bounds != null && Moved(other.Bounds))
                    parts.Add("位置移动");
                return parts.Count == 0 ? null : string.Join("；", parts);
            }

            private bool Moved(double[] other)
            {
                for (int i = 0; i < 4; i++)
                    if (Math.Abs(Bounds[i] - other[i]) > 0.01) return true;
                return false;
            }

            public Dictionary<string, object> ToSummary(string category)
            {
                var d = new Dictionary<string, object> { ["action"] = category, ["handle"] = Handle, ["type"] = Type, ["layer"] = Layer };
                if (Text != null) d["text"] = Text;
                if (Bounds != null) d["bounds"] = Bounds;
                return d;
            }
        }

        // ==================================================================== 表格

        private static McpExecutionResult HandleTableList(string argsJson, Document doc, Transaction tr)
        {
            var list = new List<object>();
            var ms = OpenModelSpace(tr, doc.Database);
            foreach (ObjectId id in ms)
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is Table table)) continue;
                list.Add(new Dictionary<string, object>
                {
                    ["handle"] = table.Handle.ToString(),
                    ["rows"] = table.Rows.Count,
                    ["columns"] = table.Columns.Count,
                    ["layer"] = table.Layer,
                    ["position"] = new[] { Math.Round(table.Position.X, 1), Math.Round(table.Position.Y, 1) },
                    ["preview"] = CellPreview(table, 0, 0) + " | " + CellPreview(table, 0, 1)
                });
            }

            var data = new Dictionary<string, object> { ["ok"] = true, ["count"] = list.Count, ["tables"] = list };
            return new McpExecutionResult { ToolName = "cad_table_list", Json = CadJson.Serialize(data), MutatesDrawing = false };
        }

        private static McpExecutionResult HandleTableRead(string argsJson, Document doc, Transaction tr)
        {
            var args = CadJson.Deserialize(argsJson);
            if (!TryGetTable(args, doc, tr, "cad_table_read", out Table table, out McpExecutionResult error))
                return error;

            var rows = new List<object>();
            for (int r = 0; r < table.Rows.Count; r++)
            {
                var cells = new List<string>();
                for (int c = 0; c < table.Columns.Count; c++)
                    cells.Add(table.Cells[r, c].TextString ?? string.Empty);
                rows.Add(cells);
            }

            var data = new Dictionary<string, object>
            {
                ["ok"] = true,
                ["handle"] = table.Handle.ToString(),
                ["rows"] = table.Rows.Count,
                ["columns"] = table.Columns.Count,
                ["rowsData"] = rows
            };
            return new McpExecutionResult { ToolName = "cad_table_read", Json = CadJson.Serialize(data), MutatesDrawing = false };
        }

        private static McpExecutionResult HandleTableWrite(string argsJson, Document doc, Transaction tr)
        {
            var args = CadJson.Deserialize(argsJson);
            if (!TryGetTable(args, doc, tr, "cad_table_write", out Table table, out McpExecutionResult error))
                return error;

            if (args == null || !(args.TryGetValue("cells", out var rawCells) && rawCells is System.Collections.IEnumerable seq))
                return Fail("cad_table_write", "cells array of {row,col,text} is required.");

            int written = 0;
            var errors = new List<string>();
            table.UpgradeOpen();
            foreach (var item in seq)
            {
                var cell = CadJson.Deserialize(CadJson.Serialize(item));
                int row = CadJson.GetInt(cell, "row", -1);
                int col = CadJson.GetInt(cell, "col", -1);
                string text = CadJson.GetString(cell, "text");
                if (row < 0 || col < 0) { errors.Add("行/列不能为负: row=" + row + " col=" + col); continue; }
                if (row >= table.Rows.Count || col >= table.Columns.Count) { errors.Add("越界: row=" + row + " col=" + col + "（表为 " + table.Rows.Count + "×" + table.Columns.Count + "）"); continue; }
                table.Cells[row, col].TextString = text;
                written++;
            }

            var data = new Dictionary<string, object> { ["ok"] = errors.Count == 0, ["written"] = written, ["errors"] = errors };
            return new McpExecutionResult { ToolName = "cad_table_write", Json = CadJson.Serialize(data), MutatesDrawing = true };
        }

        private static bool TryGetTable(Dictionary<string, object> args, Document doc, Transaction tr,
                                        string tool, out Table table, out McpExecutionResult error)
        {
            table = null;
            error = null;
            string hex = CadJson.GetString(args, "handle");
            if (hex.Length == 0)
            { error = Fail(tool, "handle is required."); return false; }
            if (!long.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out long val) ||
                !doc.Database.TryGetObjectId(new Handle(val), out ObjectId id) || id.IsNull ||
                !(tr.GetObject(id, OpenMode.ForRead) is Table t))
            { error = Fail(tool, "Handle 不是 Table 实体: " + hex); return false; }
            table = t;
            return true;
        }

        private static string CellPreview(Table table, int r, int c)
        {
            if (r >= table.Rows.Count || c >= table.Columns.Count) return string.Empty;
            string s = table.Cells[r, c].TextString ?? string.Empty;
            return s.Length <= 12 ? s : s.Substring(0, 12) + "…";
        }

        // ==================================================================== 外部参照

        private static McpExecutionResult HandleXrefList(string argsJson, Document doc, Transaction tr)
        {
            var list = new List<object>();
            var db = doc.Database;
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            foreach (ObjectId id in bt)
            {
                var btr = (BlockTableRecord)tr.GetObject(id, OpenMode.ForRead);
                if (!btr.IsFromExternalReference) continue;
                list.Add(new Dictionary<string, object>
                {
                    ["name"] = btr.Name,
                    ["path"] = btr.PathName,
                    ["isUnloaded"] = btr.IsUnloaded,
                    ["isResolved"] = !btr.IsUnloaded && File.Exists(btr.PathName)
                });
            }

            var data = new Dictionary<string, object> { ["ok"] = true, ["count"] = list.Count, ["xrefs"] = list };
            return new McpExecutionResult { ToolName = "cad_xref_list", Json = CadJson.Serialize(data), MutatesDrawing = false };
        }

        private static McpExecutionResult HandleXrefUpdate(string argsJson, Document doc, Transaction tr)
        {
            var args = CadJson.Deserialize(argsJson);
            string name = CadJson.GetString(args, "name");
            string newPath = Environment.ExpandEnvironmentVariables(CadJson.GetString(args, "new_path")).Trim();
            string action = CadJson.GetString(args, "action", "reload").ToLowerInvariant();

            if (name.Length == 0)
                return Fail("cad_xref_update", "name is required (from cad_xref_list).");

            var db = doc.Database;
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            if (!bt.Has(name))
                return Fail("cad_xref_update", "找不到块: " + name);

            var btr = (BlockTableRecord)tr.GetObject(bt[name], OpenMode.ForWrite);
            if (!btr.IsFromExternalReference)
                return Fail("cad_xref_update", "块 " + name + " 不是外部参照。");

            var data = new Dictionary<string, object> { ["ok"] = true, ["name"] = name };

            if (newPath.Length > 0)
            {
                if (!File.Exists(newPath))
                    return Fail("cad_xref_update", "新路径文件不存在: " + newPath);
                btr.UpgradeOpen();
                btr.PathName = newPath;
                data["repointedTo"] = newPath;
            }

            switch (action)
            {
                case "unload":
                    btr.IsUnloaded = true;
                    data["action"] = "unloaded";
                    break;
                case "reload_all":
                    var allXrefs = new ObjectIdCollection();
                    foreach (ObjectId id in bt)
                    {
                        var r = (BlockTableRecord)tr.GetObject(id, OpenMode.ForRead);
                        if (r.IsFromExternalReference) allXrefs.Add(id);
                    }
                    if (allXrefs.Count > 0) db.ReloadXrefs(allXrefs);
                    data["action"] = "reloaded_all";
                    data["reloadedCount"] = allXrefs.Count;
                    break;
                default: // reload
                    btr.IsUnloaded = false;
                    db.ReloadXrefs(new ObjectIdCollection(new[] { btr.ObjectId }));
                    data["action"] = "reloaded";
                    break;
            }

            data["path"] = btr.PathName;
            return new McpExecutionResult { ToolName = "cad_xref_update", Json = CadJson.Serialize(data), MutatesDrawing = true };
        }

        // ==================================================================== 批量图框打印

        /// <summary>一个探测到的图框：窗口范围、边界实体句柄与图号候选。</summary>
        private sealed class FrameRegion
        {
            public double MinX, MinY, MaxX, MaxY;
            public string Handle = string.Empty;
            /// <summary>图号候选：来自块属性或框内文字，可能为空。</summary>
            public string SheetNoCandidate = string.Empty;
        }

        /// <summary>
        /// Model 空间多图框批量出 PDF：每框一个文件，纸张按图框实际尺寸自适应。
        /// 逐框独立 try/catch 上报——单框失败不中断、不虚报成功。
        /// </summary>
        private static McpExecutionResult HandleBatchPlotFrames(string argsJson, Document doc, Transaction tr)
        {
            var args = CadJson.Deserialize(argsJson);
            bool dryRun = CadJson.GetBool(args, "dry_run", false);
            bool autoDetect = CadJson.GetBool(args, "auto_detect", true);
            string device = CadJson.GetString(args, "device", "DWG To PDF.pc3");
            string outputDir = CadJson.GetString(args, "output_dir");
            string layerFilter = CadJson.GetString(args, "layer");
            var explicitHandles = GetStringList(args, "frame_handles");
            var nameTags = GetStringList(args, "name_attribute_tags");
            if (nameTags.Count == 0)
                nameTags.AddRange(new[] { "图号", "DWG_NO", "DRAWING_NO", "SHEET_NO", "图号dwgno" });

            try
            {
                // 1) 图框列表：显式 handle 优先，否则自动探测。
                List<FrameRegion> frames;
                if (explicitHandles.Count > 0)
                {
                    frames = new List<FrameRegion>();
                    List<TextItem> texts = null;
                    foreach (string hex in explicitHandles)
                    {
                        if (!long.TryParse(hex, NumberStyles.HexNumber, null, out long hVal))
                            return Fail("cad_batch_plot_frames", "无效的图框句柄: " + hex);
                        if (!doc.Database.TryGetObjectId(new Handle(hVal), out ObjectId id) || id.IsNull)
                            return Fail("cad_batch_plot_frames", "未找到图框实体: " + hex);
                        var ent = (Entity)tr.GetObject(id, OpenMode.ForRead);
                        Extents3d ext = ent.GeometricExtents;
                        var frame = new FrameRegion
                        {
                            MinX = ext.MinPoint.X, MinY = ext.MinPoint.Y,
                            MaxX = ext.MaxPoint.X, MaxY = ext.MaxPoint.Y,
                            Handle = hex
                        };
                        if (ent is BlockReference br) frame.SheetNoCandidate = ReadSheetNumberFromAttributes(br, tr, nameTags);
                        if (string.IsNullOrWhiteSpace(frame.SheetNoCandidate))
                        {
                            // 非块图框（多段线矩形）也尝试从框内文字读图号
                            if (texts == null) texts = CollectTexts(doc, tr);
                            frame.SheetNoCandidate = FindSheetNumberInRegion(texts, ext);
                        }
                        frames.Add(frame);
                    }
                }
                else if (autoDetect)
                {
                    frames = DetectFrameRegions(doc, tr, nameTags, layerFilter);
                }
                else
                {
                    return Fail("cad_batch_plot_frames",
                        "auto_detect=false 且未提供 frame_handles。请显式传图框边界实体句柄，或开启 auto_detect。");
                }

                if (frames.Count == 0)
                    return Fail("cad_batch_plot_frames",
                        "未探测到图框。请确认 Model 空间存在图框块（含\"图框/titleblock\"名称或图号属性）或闭合矩形图框轮廓；"
                        + "若图框在特定图层上，可用 layer 参数限定（如 layer='FRAME_LAYER'）；"
                        + "也可以用 frame_handles 显式指定边界实体句柄。");

                // 2) 阅读顺序排序：先上排后下排（Y 降序），同排从左到右（X 升序）。
                frames.Sort((a, b) =>
                {
                    int byY = b.MaxY.CompareTo(a.MaxY);
                    if (Math.Abs(a.MaxY - b.MaxY) > (a.MaxY - a.MinY + b.MaxY - b.MinY) * 0.25) return byY;
                    return a.MinX.CompareTo(b.MinX);
                });

                // 2b) 纸张/比例：读设备媒体清单，推断图纸单位→毫米比例（如 0.01mm/unit 时 scale=100），
                //     逐框按"图框尺寸 ÷ 比例"匹配纸张。dry_run 预览与正式出图共用同一选择，避免不一致。
                var validator = PlotSettingsValidator.Current;
                if (!CommandService.Contains(validator.GetPlotDeviceList(), device))
                    return Fail("cad_batch_plot_frames", "本机未安装打印设备: " + device);
                List<MediaInfo> mediaList = ReadMediaList(validator, device);
                double drawingScale = ResolveDrawingScale(frames, mediaList);
                var mediaPerFrame = new List<MediaInfo>(frames.Count);
                foreach (var frame in frames)
                    mediaPerFrame.Add(PickMediaForFrame(frame, mediaList, drawingScale));

                // 3) dry_run：只报告清单，不打印。
                if (dryRun)
                {
                    var preview = new List<object>();
                    int i = 0;
                    foreach (var frame in frames)
                    {
                        i++;
                        preview.Add(new Dictionary<string, object>
                        {
                            ["index"] = i,
                            ["sheet_no"] = string.IsNullOrWhiteSpace(frame.SheetNoCandidate) ? "(未识别)" : frame.SheetNoCandidate,
                            ["handle"] = frame.Handle,
                            ["min_x"] = Math.Round(frame.MinX, 2),
                            ["min_y"] = Math.Round(frame.MinY, 2),
                            ["max_x"] = Math.Round(frame.MaxX, 2),
                            ["max_y"] = Math.Round(frame.MaxY, 2),
                            ["width"] = Math.Round(frame.MaxX - frame.MinX, 1),
                            ["height"] = Math.Round(frame.MaxY - frame.MinY, 1),
                            ["paper"] = mediaPerFrame[i - 1] != null ? mediaPerFrame[i - 1].Name : "(设备默认)"
                        });
                    }
                    var previewData = new Dictionary<string, object>
                    {
                        ["ok"] = true,
                        ["dry_run"] = true,
                        ["frameCount"] = frames.Count,
                        ["drawingScale"] = drawingScale > 0 ? Math.Round(drawingScale, 4) : 0,
                        ["frames"] = preview,
                        ["note"] = "这是 dry_run 预览，未打印（width/height 为图纸单位；paper 为按图框尺寸匹配的纸张）。确认清单无误后以 dry_run=false 或省略该参数正式出图。"
                    };
                    return new McpExecutionResult { ToolName = "cad_batch_plot_frames", Json = CadJson.Serialize(previewData), MutatesDrawing = false };
                }

                // 4) 输出目录：默认会话 Exports\Frames；显式路径走白名单校验（与 Office 服务同策略）。
                string resolvedDir;
                if (string.IsNullOrWhiteSpace(outputDir))
                    resolvedDir = Path.Combine(CadEngineHost.ExportsDirectory, "Frames");
                else
                {
                    string candidate = Path.IsPathRooted(outputDir)
                        ? outputDir
                        : Path.Combine(CadEngineHost.ExportsDirectory, outputDir);
                    try
                    {
                        string full = Path.GetFullPath(candidate);
                        string exportRoot = Path.GetFullPath(CadEngineHost.ExportsDirectory)
                            .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                            + Path.DirectorySeparatorChar;
                        if (!full.StartsWith(exportRoot, StringComparison.OrdinalIgnoreCase)
                            && !full.StartsWith(Path.GetFullPath(CadEngineHost.RootDirectory)
                                .TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                                + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                            return Fail("cad_batch_plot_frames", "output_dir 必须位于工作区目录内: " + outputDir);
                        resolvedDir = full;
                    }
                    catch (Exception ex) { return Fail("cad_batch_plot_frames", "output_dir 无效: " + ex.Message); }
                }
                if (!CadSafetyPolicy.IsWithinRoots(resolvedDir, new[] { CadEngineHost.ExportsDirectory, CadEngineHost.RootDirectory }))
                    return Fail("cad_batch_plot_frames", "Output directory is outside the workspace or contains a junction.");
                Directory.CreateDirectory(resolvedDir);

                // 6) 逐框出图。每框独立 try/catch：单框失败记 error，不中断批次。
                var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                var results = new List<object>();
                int index = 0, succeeded = 0, failed = 0;
                foreach (var frame in frames)
                {
                    index++;
                    MediaInfo frameMedia = mediaPerFrame[index - 1];
                    var item = new Dictionary<string, object>
                    {
                        ["index"] = index,
                        ["sheet_no"] = string.IsNullOrWhiteSpace(frame.SheetNoCandidate) ? "frame_" + index.ToString("D3") : frame.SheetNoCandidate,
                        ["handle"] = frame.Handle,
                        ["paper"] = frameMedia != null ? frameMedia.Name : "(设备默认)"
                    };
                    try
                    {
                        string sheetNo = SanitizeFileName(item["sheet_no"].ToString());
                        sheetNo = UniqueFileName(sheetNo, usedNames, index);
                        string pdfPath = Path.Combine(resolvedDir, sheetNo + ".pdf");
                        while (File.Exists(pdfPath))
                        {
                            sheetNo = UniqueFileName(sheetNo, usedNames, index);
                            pdfPath = Path.Combine(resolvedDir, sheetNo + ".pdf");
                        }
                        string outputError = CadSafetyPolicy.ValidateOutputPath(ref pdfPath, ".pdf", false);
                        if (outputError != null) throw new InvalidOperationException(outputError);

                        PlotFrameToPdf(doc, tr, frame, device, pdfPath, validator, frameMedia, drawingScale);

                        var info = new FileInfo(pdfPath);
                        if (!info.Exists || info.Length == 0)
                        {
                            item["ok"] = false;
                            item["error"] = "出图流程结束但 PDF 未生成";
                        }
                        else
                        {
                            item["ok"] = true;
                            item["pdf"] = pdfPath;
                            item["bytes"] = info.Length;
                            succeeded++;
                        }
                    }
                    catch (Exception ex)
                    {
                        item["ok"] = false;
                        item["error"] = ex.Message;
                    }
                    if (!Convert.ToBoolean(item["ok"])) failed++;
                    results.Add(item);
                }

                var data = new Dictionary<string, object>
                {
                    ["ok"] = failed == 0,
                    ["frameCount"] = frames.Count,
                    ["succeeded"] = succeeded,
                    ["failed"] = failed,
                    ["outputDir"] = resolvedDir,
                    ["results"] = results
                };
                return new McpExecutionResult { ToolName = "cad_batch_plot_frames", Json = CadJson.Serialize(data), MutatesDrawing = false };
            }
            catch (Exception ex)
            {
                return Fail("cad_batch_plot_frames", "批量打印失败: " + ex.Message);
            }
        }

        /// <summary>
        /// 图框探测（两级策略）：
        /// 级 1：图框块 —— 块名含"图框/titleblock/frame"或含图号类属性、外接矩形比例合理。
        /// 级 2：闭合矩形轮廓 —— Closed 轻量多段线/旧式 Polyline2d 矩形，取互相包含的最外层。
        /// 尺寸阈值全部按"相对全图范围"计算，不写死毫米数——图纸单位可能是 mm、cm、0.01mm 等
        /// （历史缺陷：写死固定尺寸范围会把采用非毫米单位的图框全部过滤掉）。
        /// </summary>
        private static List<FrameRegion> DetectFrameRegions(Document doc, Transaction tr, List<string> nameTags, string layerFilter)
        {
            var db = doc.Database;
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);

            // 全图范围（探测阈值用）：优先按实体实际范围（db.Extmin/Extmax 可能是旧值或带异常 Z）。
            Extents3d modelExtents;
            try { modelExtents = ComputeModelExtents(ms, tr); }
            catch { modelExtents = new Extents3d(db.Extmin, db.Extmax); }
            double modelW = Math.Max(1.0, modelExtents.MaxPoint.X - modelExtents.MinPoint.X);
            double modelH = Math.Max(1.0, modelExtents.MaxPoint.Y - modelExtents.MinPoint.Y);
            double modelArea = modelW * modelH;
            // 相对阈值：图框最小边至少是全图短边的 0.5%，面积至少是全图面积的 1/5000。
            // 这样多图框图纸里最小的 A5 框与 A2 框都能通过，
            // 而图框内部的标题栏小格、细长线框会被挡掉。
            double minSide = Math.Min(modelW, modelH) * 0.005;
            double minArea = modelArea / 5000.0;

            bool LayerOk(Entity ent)
                => string.IsNullOrWhiteSpace(layerFilter)
                   || string.Equals(ent.Layer, layerFilter.Trim(), StringComparison.OrdinalIgnoreCase);

            var candidates = new List<FrameRegion>();

            // ---- 级 1：图框块 ----
            foreach (ObjectId id in ms)
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is BlockReference br)) continue;
                if (!LayerOk(br)) continue;
                Extents3d ext;
                try { ext = br.GeometricExtents; } catch { continue; }
                double w = ext.MaxPoint.X - ext.MinPoint.X, h = ext.MaxPoint.Y - ext.MinPoint.Y;
                if (w < minSide || h < minSide) continue;
                if (w / h > 10.0 || h / w > 10.0) continue;
                if (w * h < minArea) continue;

                bool nameLikeFrame = ContainsFrameMarker(br.Name);
                string sheetNo = ReadSheetNumberFromAttributes(br, tr, nameTags);
                if (nameLikeFrame || !string.IsNullOrEmpty(sheetNo))
                {
                    candidates.Add(new FrameRegion
                    {
                        MinX = ext.MinPoint.X, MinY = ext.MinPoint.Y,
                        MaxX = ext.MaxPoint.X, MaxY = ext.MaxPoint.Y,
                        Handle = br.Handle.ToString(), SheetNoCandidate = sheetNo
                    });
                }
            }

            // ---- 级 2：闭合矩形轮廓（无块命中时兜底）----
            if (candidates.Count == 0)
            {
                List<TextItem> texts = null;
                foreach (ObjectId id in ms)
                {
                    var ent = tr.GetObject(id, OpenMode.ForRead) as Entity;
                    if (ent == null || !LayerOk(ent)) continue;

                    Extents3d ext = new Extents3d();
                    bool isRect = false;
                    try
                    {
                        if (ent is Polyline poly)
                        {
                            isRect = IsClosedRectangle(poly, out ext);
                        }
                        else if (ent is Polyline2d poly2)
                        {
                            isRect = IsClosedRectangle(poly2, out ext, tr);
                        }
                    }
                    catch { isRect = false; }
                    if (!isRect) continue;

                    double w = ext.MaxPoint.X - ext.MinPoint.X, h = ext.MaxPoint.Y - ext.MinPoint.Y;
                    if (w < minSide || h < minSide) continue;
                    if (w / h > 10.0 || h / w > 10.0) continue;
                    if (w * h < minArea) continue;

                    if (texts == null) texts = CollectTexts(doc, tr);
                    candidates.Add(new FrameRegion
                    {
                        MinX = ext.MinPoint.X, MinY = ext.MinPoint.Y,
                        MaxX = ext.MaxPoint.X, MaxY = ext.MaxPoint.Y,
                        Handle = ent.Handle.ToString(),
                        SheetNoCandidate = FindSheetNumberInRegion(texts, ext)
                    });
                }

                // 去重：图框常是外框+内框双线，只保留互相包含关系中的最外层。
                candidates = KeepOutermost(candidates);
            }

            return candidates;
        }

        /// <summary>轻量多段线（LWPolyline）是否为闭合的正交矩形（4 条直线段，边接近水平/垂直）。</summary>
        private static bool IsClosedRectangle(Polyline poly, out Extents3d ext)
        {
            ext = new Extents3d();
            if (poly == null || !poly.Closed) return false;
            // 矩形是 4 条直线段（闭合标志独立）；允许 4~5 个顶点（部分图纸闭合点重复）。
            if (poly.NumberOfVertices < 4 || poly.NumberOfVertices > 5) return false;
            for (int i = 0; i < poly.NumberOfVertices; i++)
                if (poly.GetSegmentType(i) != SegmentType.Line) return false;

            try { ext = poly.GeometricExtents; } catch { return false; }
            double w = ext.MaxPoint.X - ext.MinPoint.X, h = ext.MaxPoint.Y - ext.MinPoint.Y;
            if (w <= 0 || h <= 0) return false;

            double span = Math.Max(w, h);
            for (int i = 0; i < poly.NumberOfVertices; i++)
            {
                var seg = poly.GetLineSegmentAt(i);
                double dx = Math.Abs(seg.EndPoint.X - seg.StartPoint.X);
                double dy = Math.Abs(seg.EndPoint.Y - seg.StartPoint.Y);
                if (Math.Min(dx, dy) > span * 0.05) return false; // 斜边 → 不是正交矩形
            }
            return true;
        }

        /// <summary>旧式 2D 多段线（Polyline2d）是否为闭合正交矩形。部分老图纸的图框用它绘制。</summary>
        private static bool IsClosedRectangle(Polyline2d poly, out Extents3d ext, Transaction tr)
        {
            ext = new Extents3d();
            if (poly == null || !poly.Closed) return false;

            var verts = new List<Point3d>();
            try
            {
                foreach (ObjectId vid in poly)
                {
                    if (tr.GetObject(vid, OpenMode.ForRead) is Vertex2d v) verts.Add(v.Position);
                }
            }
            catch { return false; }
            if (verts.Count < 4 || verts.Count > 5) return false;

            try { ext = poly.GeometricExtents; } catch { return false; }
            double w = ext.MaxPoint.X - ext.MinPoint.X, h = ext.MaxPoint.Y - ext.MinPoint.Y;
            if (w <= 0 || h <= 0) return false;

            double span = Math.Max(w, h);
            for (int i = 0; i < verts.Count; i++)
            {
                Point3d a = verts[i], b = verts[(i + 1) % verts.Count];
                double dx = Math.Abs(b.X - a.X), dy = Math.Abs(b.Y - a.Y);
                if (Math.Min(dx, dy) > span * 0.05) return false;
            }
            return true;
        }

        private static Extents3d ComputeModelExtents(BlockTableRecord ms, Transaction tr)
        {
            var ext = new Extents3d();
            bool any = false;
            foreach (ObjectId id in ms)
            {
                if (!(tr.GetObject(id, OpenMode.ForRead) is Entity ent)) continue;
                try
                {
                    var e = ent.GeometricExtents;
                    if (!any) { ext = e; any = true; }
                    else ext.AddExtents(e);
                }
                catch { }
            }
            if (!any) throw new InvalidOperationException("Model 空间没有可计算范围的图元。");
            return ext;
        }

        private static bool ContainsFrameMarker(string blockName)
        {
            if (string.IsNullOrWhiteSpace(blockName)) return false;
            string lower = blockName.ToLowerInvariant().Replace(" ", string.Empty).Replace("_", string.Empty).Replace("-", string.Empty);
            foreach (string marker in new[] { "图框", "标题栏", "titleblock", "title", "frame", "border" })
                if (lower.Contains(marker)) return true;
            return false;
        }

        /// <summary>从块属性里按候选 Tag 读图号；Tag 匹配忽略大小写与全半角差异。</summary>
        private static string ReadSheetNumberFromAttributes(BlockReference br, Transaction tr, List<string> nameTags)
        {
            foreach (ObjectId attId in br.AttributeCollection)
            {
                var att = tr.GetObject(attId, OpenMode.ForRead) as AttributeReference;
                if (att == null) continue;
                string tag = NormalizeTag(att.Tag);
                foreach (string wanted in nameTags)
                {
                    if (tag == NormalizeTag(wanted))
                    {
                        string value = (att.TextString ?? string.Empty).Trim();
                        if (!string.IsNullOrWhiteSpace(value)) return value;
                    }
                }
            }
            return string.Empty;
        }

        /// <summary>Tag 归一化：去空白、转大写、全角转半角。</summary>
        private static string NormalizeTag(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return string.Empty;
            var builder = new System.Text.StringBuilder();
            foreach (char c in tag.Trim().ToUpperInvariant())
            {
                if (c == '　') continue; // 全角空格
                builder.Append(c >= 0xFF01 && c <= 0xFF5E ? (char)(c - 0xFEE0) : c);
            }
            return builder.ToString();
        }

        /// <summary>一条文字记录（图号候选搜索用，预先收集避免逐框遍历全图）。</summary>
        private sealed class TextItem
        {
            public string Text;
            public double X;
            public double Y;
        }

        /// <summary>一次性收集 Model 空间全部 DBText/MText 的位置与文本。</summary>
        private static List<TextItem> CollectTexts(Document doc, Transaction tr)
        {
            var items = new List<TextItem>();
            try
            {
                var db = doc.Database;
                var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
                var ms = (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
                foreach (ObjectId id in ms)
                {
                    if (tr.GetObject(id, OpenMode.ForRead) is DBText dt)
                    {
                        if (!string.IsNullOrWhiteSpace(dt.TextString))
                            items.Add(new TextItem { Text = dt.TextString, X = dt.Position.X, Y = dt.Position.Y });
                    }
                    else if (tr.GetObject(id, OpenMode.ForRead) is MText mt)
                    {
                        if (!string.IsNullOrWhiteSpace(mt.Text))
                            items.Add(new TextItem { Text = mt.Text, X = mt.Location.X, Y = mt.Location.Y });
                    }
                }
            }
            catch { }
            return items;
        }

        /// <summary>在图框区域右下角 1/4 象限找图号候选文字（短、含数字或"图"）。</summary>
        private static string FindSheetNumberInRegion(List<TextItem> texts, Extents3d frame)
        {
            if (texts == null || texts.Count == 0) return string.Empty;
            double midX = (frame.MinPoint.X + frame.MaxPoint.X) / 2;
            double midY = (frame.MinPoint.Y + frame.MaxPoint.Y) / 2;
            string best = string.Empty;

            foreach (TextItem item in texts)
            {
                string text = item.Text;
                if (string.IsNullOrWhiteSpace(text) || text.Length > 32) continue;

                bool inCorner = item.X >= midX && item.Y <= midY
                    && item.X <= frame.MaxPoint.X && item.Y >= frame.MinPoint.Y;
                if (!inCorner) continue;

                bool looksLikeSheetNo = false;
                foreach (char c in text) if (char.IsDigit(c)) { looksLikeSheetNo = true; break; }
                if (!looksLikeSheetNo && text.Contains("图")) looksLikeSheetNo = true;
                if (!looksLikeSheetNo) continue;

                if (best.Length == 0 || text.Length < best.Length) best = text.Trim();
            }
            return best;
        }

        /// <summary>互相包含的去重：保留没有被任何更大候选包含的最外层框。</summary>
        private static List<FrameRegion> KeepOutermost(List<FrameRegion> frames)
        {
            var kept = new List<FrameRegion>();
            foreach (var frame in frames)
            {
                bool contained = false;
                foreach (var other in frames)
                {
                    if (ReferenceEquals(frame, other)) continue;
                    double aArea = (frame.MaxX - frame.MinX) * (frame.MaxY - frame.MinY);
                    double bArea = (other.MaxX - other.MinX) * (other.MaxY - other.MinY);
                    if (bArea <= aArea) continue;
                    bool inside = frame.MinX >= other.MinX && frame.MinY >= other.MinY
                        && frame.MaxX <= other.MaxX && frame.MaxY <= other.MaxY;
                    if (inside) { contained = true; break; }
                }
                if (!contained) kept.Add(frame);
            }
            return kept;
        }

        /// <summary>
        /// 单框出图：PlotType.Window + 窗口=图框精确边界 + 纸张按图框尺寸自适应 + ScaleToFit。
        /// 双顺序容错写法与 ViewService.PlotToPng 一致（不同核心对先切类型还是先设窗口表现不一）。
        /// </summary>
        private static void PlotFrameToPdf(Document doc, Transaction tr, FrameRegion frame,
                                           string device, string pdfPath, PlotSettingsValidator validator,
                                           MediaInfo media, double drawingScale)
        {
            var db = doc.Database;
            var space = CadSpaces.Find(db, tr, "Model");
            if (space == null) throw new InvalidOperationException("Model 空间不存在。");
            var layout = (Layout)tr.GetObject(space.LayoutId, OpenMode.ForRead);

            double frameW = frame.MaxX - frame.MinX;
            double frameH = frame.MaxY - frame.MinY;
            if (frameW <= 0 || frameH <= 0) throw new InvalidOperationException("图框范围退化，无法出图。");

            using (ForegroundPlotScope.Enter())
            // PlotSettings 的 modelType 必须与布局类型一致：Model 布局是 true。
            // 历史缺陷：这里写死 false（纸张空间类型），PlotInfoValidator.Validate 直接抛
            // eWrongObjectType，42 个图框全部失败。取 layout.ModelType 才是正确来源。
            using (var settings = new PlotSettings(layout.ModelType))
            using (var plotInfo = new PlotInfo())
            using (var pageInfo = new PlotPageInfo())
            using (var infoValidator = new PlotInfoValidator())
            using (PlotEngine engine = PlotFactory.CreatePublishEngine())
            {
                settings.CopyFrom(layout);

                validator.SetPlotConfigurationName(settings, device, null);
                validator.RefreshLists(settings);

                // 纸张自适应：按"图框尺寸 ÷ 图纸比例"匹配到的 ISO 纸张（横竖按图框宽高关系决定）。
                // 挑纸张是尽力而为：失败就保持设备默认纸张，ScaleToFit 保证内容仍铺满页面。
                if (media != null)
                {
                    try { validator.SetCanonicalMediaName(settings, media.Name); } catch { }
                }
                else if (drawingScale > 0)
                {
                    try
                    {
                        validator.SetClosestMediaName(settings,
                            frameW / drawingScale, frameH / drawingScale, PlotPaperUnit.Millimeters, true);
                    }
                    catch { }
                }

                try
                {
                    string styleSheet = layout.CurrentStyleSheet;
                    if (!string.IsNullOrWhiteSpace(styleSheet))
                        validator.SetCurrentStyleSheet(settings, styleSheet);
                }
                catch { }

                // 范围：窗口 = 图框精确边界（双顺序容错）。
                var windowArea = new Extents2d(frame.MinX, frame.MinY, frame.MaxX, frame.MaxY);
                bool windowApplied = false;
                try
                {
                    validator.SetPlotType(settings, PlotType.Window);
                    validator.SetPlotWindowArea(settings, windowArea);
                    windowApplied = true;
                }
                catch
                {
                    try
                    {
                        validator.SetPlotWindowArea(settings, windowArea);
                        validator.SetPlotType(settings, PlotType.Window);
                        windowApplied = true;
                    }
                    catch { }
                }
                if (!windowApplied)
                    throw new InvalidOperationException("打印窗口设置失败（该设备不支持 Window 范围出图）。");

                // 纸张方向与图框方向不一致时旋转 90°（横版纸配竖版图框，或反之）。
                try
                {
                    bool frameLandscape = frameW >= frameH;
                    bool mediaLandscape = media == null || media.WidthMm >= media.HeightMm;
                    validator.SetPlotRotation(settings,
                        frameLandscape == mediaLandscape ? PlotRotation.Degrees000 : PlotRotation.Degrees090);
                }
                catch { }

                try { validator.SetPlotCentered(settings, true); } catch { }
                validator.SetUseStandardScale(settings, true);
                validator.SetStdScaleType(settings, StdScaleType.ScaleToFit);

                plotInfo.Layout = layout.ObjectId;
                plotInfo.OverrideSettings = settings;
                infoValidator.MediaMatchingPolicy = MatchingPolicy.MatchEnabled;
                infoValidator.Validate(plotInfo);

                string documentName = Path.GetFileName(db.Filename);
                if (string.IsNullOrWhiteSpace(documentName)) documentName = "drawing";

                engine.BeginPlot(null, null);
                engine.BeginDocument(plotInfo, documentName, null, 1, true, pdfPath);
                engine.BeginPage(pageInfo, plotInfo, true, null);
                engine.BeginGenerateGraphics(null);
                engine.EndGenerateGraphics(null);
                engine.EndPage(null);
                engine.EndDocument(null);
                engine.EndPlot(null);
            }
        }

        /// <summary>设备媒体清单里的一张纸：canonical 名称 + 毫米尺寸。</summary>
        private sealed class MediaInfo
        {
            public string Name;
            public double WidthMm;
            public double HeightMm;
        }

        /// <summary>
        /// 读设备的纸张清单并解析名称里的毫米尺寸（如 "ISO_full_bleed_A3_(420.00_x_297.00_MM)"）。
        /// 解析不出毫米尺寸的条目（如自定义非标名）不纳入匹配，由调用方回退设备默认纸。
        /// </summary>
        private static List<MediaInfo> ReadMediaList(PlotSettingsValidator validator, string device)
        {
            var list = new List<MediaInfo>();
            try
            {
                using (var probe = new PlotSettings(true))
                {
                    validator.SetPlotConfigurationName(probe, device, null);
                    validator.RefreshLists(probe);
                    StringCollection names = validator.GetCanonicalMediaNameList(probe);
                    if (names == null) return list;
                    foreach (string name in names)
                    {
                        if (string.IsNullOrWhiteSpace(name)) continue;
                        var match = System.Text.RegularExpressions.Regex.Match(
                            name, @"\((\d+(?:\.\d+)?)_x_(\d+(?:\.\d+)?)_MM\)", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                        if (!match.Success) continue;
                        if (!double.TryParse(match.Groups[1].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double w)) continue;
                        if (!double.TryParse(match.Groups[2].Value, NumberStyles.Any, CultureInfo.InvariantCulture, out double h)) continue;
                        if (w <= 0 || h <= 0) continue;
                        list.Add(new MediaInfo { Name = name, WidthMm = w, HeightMm = h });
                    }
                }
            }
            catch { }
            return list;
        }

        /// <summary>
        /// 推断"图纸单位 → 毫米"的比例（例如图纸按 0.01mm 绘制时，A3 图框宽 42000 单位，
        /// scale = 42000 / 420 = 100）。做法：对每个图框 × 每张标准纸张求候选比例
        /// s = 图框长边 / 纸张长边，只保留短边也成比例（误差 ≤2%）的候选，
        /// 取出现次数最多的 1% 分桶的中位数。没有候选返回 0（调用方走宽高比兜底）。
        /// </summary>
        private static double ResolveDrawingScale(List<FrameRegion> frames, List<MediaInfo> mediaList)
        {
            if (frames == null || frames.Count == 0 || mediaList == null || mediaList.Count == 0) return 0;
            var buckets = new Dictionary<int, List<double>>();
            foreach (FrameRegion frame in frames)
            {
                double fW = frame.MaxX - frame.MinX, fH = frame.MaxY - frame.MinY;
                double fLong = Math.Max(fW, fH), fShort = Math.Min(fW, fH);
                if (fLong <= 0 || fShort <= 0) continue;
                foreach (MediaInfo media in mediaList)
                {
                    double pLong = Math.Max(media.WidthMm, media.HeightMm);
                    double pShort = Math.Min(media.WidthMm, media.HeightMm);
                    if (pLong <= 0 || pShort <= 0) continue;
                    double s = fLong / pLong;
                    if (s <= 0) continue;
                    double predictedShort = s * pShort;
                    double err = Math.Abs(predictedShort - fShort) / fShort;
                    if (err > 0.02) continue;
                    int bucket = (int)Math.Round(Math.Log(s, 1.01)); // 1% 分桶
                    if (!buckets.TryGetValue(bucket, out List<double> list)) { list = new List<double>(); buckets[bucket] = list; }
                    list.Add(s);
                }
            }
            if (buckets.Count == 0) return 0;

            List<double> best = null;
            foreach (var pair in buckets)
            {
                if (best == null || pair.Value.Count > best.Count) best = pair.Value;
            }
            best.Sort();
            return best[best.Count / 2];
        }

        /// <summary>
        /// 给一个图框选纸：
        /// 1) 已知图纸比例：按"图框尺寸 ÷ 比例"直接对毫米尺寸匹配（A2 图框→A2 纸，不串同系列幅面）；
        /// 2) 比例未知或没有尺寸对得上的：按宽高比最接近的纸张兜底，同比例时取面积最接近图框的
        ///    （比例也未知时取最接近 A3 幅面的，工程图最常见）。ScaleToFit 保证内容铺满。
        /// </summary>
        private static MediaInfo PickMediaForFrame(FrameRegion frame, List<MediaInfo> mediaList, double scale)
        {
            if (mediaList == null || mediaList.Count == 0) return null;
            double fW = frame.MaxX - frame.MinX, fH = frame.MaxY - frame.MinY;
            double fLong = Math.Max(fW, fH), fShort = Math.Min(fW, fH);
            if (fLong <= 0 || fShort <= 0) return null;

            // 1) 按比例直接匹配毫米尺寸。
            if (scale > 0)
            {
                MediaInfo exact = null;
                double bestErr = double.MaxValue;
                foreach (MediaInfo media in mediaList)
                {
                    double pLong = Math.Max(media.WidthMm, media.HeightMm);
                    double pShort = Math.Min(media.WidthMm, media.HeightMm);
                    double errLong = Math.Abs(pLong * scale - fLong) / fLong;
                    double errShort = Math.Abs(pShort * scale - fShort) / fShort;
                    double err = Math.Max(errLong, errShort);
                    if (err < bestErr) { bestErr = err; exact = media; }
                }
                if (exact != null && bestErr <= 0.05) return exact;
            }

            // 2) 宽高比兜底：先找比例最接近的纸张，再在同比例组里按尺寸选一张。
            double frameRatio = fLong / fShort;
            double bestRatioErr = double.MaxValue;
            var ratioClose = new List<MediaInfo>();
            foreach (MediaInfo media in mediaList)
            {
                double pLong = Math.Max(media.WidthMm, media.HeightMm);
                double pShort = Math.Min(media.WidthMm, media.HeightMm);
                double mediaRatio = pLong / pShort;
                double err = Math.Abs(mediaRatio - frameRatio) / frameRatio;
                if (err < bestRatioErr - 0.002)
                {
                    bestRatioErr = err;
                    ratioClose.Clear();
                    ratioClose.Add(media);
                }
                else if (Math.Abs(err - bestRatioErr) <= 0.002)
                {
                    ratioClose.Add(media);
                }
            }
            if (ratioClose.Count == 0) return null;

            MediaInfo chosen = ratioClose[0];
            double chosenScore = double.MaxValue;
            double targetArea = scale > 0
                ? (fLong / scale) * (fShort / scale)          // 图框的真实毫米面积
                : 420.0 * 297.0;                              // 比例未知：以 A3 为默认目标
            foreach (MediaInfo media in ratioClose)
            {
                double mediaArea = media.WidthMm * media.HeightMm;
                double score = Math.Abs(mediaArea - targetArea);
                if (score < chosenScore) { chosenScore = score; chosen = media; }
            }
            return chosen;
        }

        /// <summary>文件名清洗：路径非法字符替换为下划线，空结果回退 frame。</summary>
        private static string SanitizeFileName(string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "frame";
            var builder = new System.Text.StringBuilder();
            foreach (char c in name.Trim())
            {
                bool invalid = c == '\\' || c == '/' || c == ':' || c == '*' || c == '?' || c == '"' || c == '<' || c == '>' || c == '|';
                builder.Append(invalid ? '_' : c);
            }
            string result = builder.ToString().Trim();
            return result.Length == 0 ? "frame" : result;
        }

        /// <summary>重名自动加后缀 _2/_3…，保证同批次内文件名唯一。</summary>
        private static string UniqueFileName(string baseName, HashSet<string> usedNames, int index)
        {
            string candidate = baseName;
            int suffix = 2;
            while (!usedNames.Add(candidate))
            {
                candidate = baseName + "_" + suffix;
                suffix++;
                if (suffix > 999) { candidate = baseName + "_" + index; break; }
            }
            return candidate;
        }

        // ==================================================================== 公共

        private static BlockTableRecord OpenModelSpace(Transaction tr, Database db)
        {
            var bt = (BlockTable)tr.GetObject(db.BlockTableId, OpenMode.ForRead);
            return (BlockTableRecord)tr.GetObject(bt[BlockTableRecord.ModelSpace], OpenMode.ForRead);
        }

        private static List<string> GetStringList(Dictionary<string, object> args, string key)
        {
            var list = new List<string>();
            if (args != null && args.TryGetValue(key, out var raw) && raw is System.Collections.IEnumerable seq && !(raw is string))
            {
                foreach (var item in seq)
                {
                    string s = Convert.ToString(item);
                    if (!string.IsNullOrWhiteSpace(s)) list.Add(s);
                }
            }
            return list;
        }

        private static McpExecutionResult Fail(string tool, string error)
            => new McpExecutionResult { ToolName = tool, Json = "{\"ok\":false,\"error\":\"" + error.Replace("\"", "'") + "\"}", MutatesDrawing = false };
    }
}
