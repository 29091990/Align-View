using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace Align.Services
{
    public static class ViewportAlignmentService
    {
        private const double TOL = 1e-6;

        /// <summary>
        /// Lấy tất cả Viewport chứa Floor Plan hoặc Ceiling Plan trên các Sheet.
        /// </summary>
        public static List<ViewportInfo> GetPlanViewports(Document doc)
        {
            var result = new List<ViewportInfo>();

            var sheets = new FilteredElementCollector(doc)
                .OfClass(typeof(ViewSheet))
                .Cast<ViewSheet>()
                .Where(s => !s.IsPlaceholder);

            foreach (var sheet in sheets)
            {
                var viewportIds = sheet.GetAllViewports();
                foreach (var vpId in viewportIds)
                {
                    var viewport = doc.GetElement(vpId) as Viewport;
                    if (viewport == null) continue;

                    var view = doc.GetElement(viewport.ViewId) as ViewPlan;
                    if (view == null) continue;

                    if (view.ViewType != ViewType.FloorPlan && view.ViewType != ViewType.CeilingPlan)
                        continue;

                    result.Add(new ViewportInfo
                    {
                        Viewport = viewport,
                        View = view,
                        Sheet = sheet
                    });
                }
            }

            return result;
        }

        /// <summary>
        /// Lấy boundary của CropBox trong tọa độ World (model coordinates).
        /// Xử lý đúng cho cả Floor Plan và Ceiling Plan (reflected view có BasisX = -X).
        /// </summary>
        private static void GetCropInWorldCoords(ViewPlan view,
            out double minX, out double minY, out double maxX, out double maxY)
        {
            BoundingBoxXYZ crop = view.CropBox;
            Transform t = crop.Transform;

            // Chuyển 2 góc crop box sang tọa độ World
            XYZ corner1 = t.OfPoint(crop.Min);
            XYZ corner2 = t.OfPoint(crop.Max);

            // Normalize: đảm bảo min < max (Ceiling Plan có thể bị đảo X do reflected)
            minX = Math.Min(corner1.X, corner2.X);
            minY = Math.Min(corner1.Y, corner2.Y);
            maxX = Math.Max(corner1.X, corner2.X);
            maxY = Math.Max(corner1.Y, corner2.Y);
        }

        /// <summary>
        /// Set CropBox của view bao trùm chính xác world rectangle [worldMinX..worldMaxX] x [worldMinY..worldMaxY].
        /// Giữ nguyên Transform của view để Revit hiểu đúng orientation.
        /// </summary>
        private static void SetCropFromWorldCoords(ViewPlan view,
            double worldMinX, double worldMinY, double worldMaxX, double worldMaxY)
        {
            BoundingBoxXYZ currentCrop = view.CropBox;
            Transform t = currentCrop.Transform;
            Transform tInverse = t.Inverse;

            // Chuyển 4 góc world rectangle về local view coords
            XYZ l1 = tInverse.OfPoint(new XYZ(worldMinX, worldMinY, 0));
            XYZ l2 = tInverse.OfPoint(new XYZ(worldMaxX, worldMinY, 0));
            XYZ l3 = tInverse.OfPoint(new XYZ(worldMaxX, worldMaxY, 0));
            XYZ l4 = tInverse.OfPoint(new XYZ(worldMinX, worldMaxY, 0));

            double localMinX = Math.Min(Math.Min(l1.X, l2.X), Math.Min(l3.X, l4.X));
            double localMinY = Math.Min(Math.Min(l1.Y, l2.Y), Math.Min(l3.Y, l4.Y));
            double localMaxX = Math.Max(Math.Max(l1.X, l2.X), Math.Max(l3.X, l4.X));
            double localMaxY = Math.Max(Math.Max(l1.Y, l2.Y), Math.Max(l3.Y, l4.Y));

            BoundingBoxXYZ newCrop = new BoundingBoxXYZ();
            // QUAN TRỌNG: phải copy Transform, nếu không Revit dùng Identity và sai cho ceiling plan
            newCrop.Transform = t;
            newCrop.Min = new XYZ(localMinX, localMinY, currentCrop.Min.Z);
            newCrop.Max = new XYZ(localMaxX, localMaxY, currentCrop.Max.Z);

            view.CropBox = newCrop;
            view.CropBoxActive = true;
        }

        /// <summary>
        /// Tắt Annotation Crop để loại padding gây sai lệch giữa Floor và Ceiling Plan.
        /// </summary>
        private static void DisableAnnotationCrop(ViewPlan view)
        {
            try
            {
                Parameter p = view.get_Parameter(BuiltInParameter.VIEWER_ANNOTATION_CROP_ACTIVE);
                if (p != null && !p.IsReadOnly)
                    p.Set(0);
            }
            catch
            {
            }
        }

        /// <summary>
        /// Tính tâm CONTENT của viewport trên sheet, loại trừ phần view title (label).
        /// Đây là vị trí thực sự của tâm crop region trên sheet.
        ///
        /// Vấn đề: Viewport.GetBoxCenter() trả về tâm của box BAO GỒM cả title bar.
        /// Title bar (~1") gây offset Y, và label width khác crop width gây offset X nhỏ.
        ///
        /// Giải pháp: Lấy box outline trừ đi label outline để có content outline thực sự.
        /// </summary>
        private static XYZ GetContentCenterOnSheet(Viewport vp)
        {
            Outline box = vp.GetBoxOutline();
            XYZ bMin = box.MinimumPoint;
            XYZ bMax = box.MaximumPoint;

            // Mặc định content = toàn bộ box
            double cMinX = bMin.X, cMinY = bMin.Y;
            double cMaxX = bMax.X, cMaxY = bMax.Y;

            try
            {
                Outline label = vp.GetLabelOutline();
                XYZ lMin = label.MinimumPoint;
                XYZ lMax = label.MaximumPoint;

                // Kiểm tra label có hợp lệ không (một số viewport không có label)
                bool labelValid = (lMax.X - lMin.X) > TOL && (lMax.Y - lMin.Y) > TOL;

                if (labelValid)
                {
                    // Xác định label nằm ở cạnh nào của box và cắt phần đó ra
                    bool labelTouchesBottom = Math.Abs(lMin.Y - bMin.Y) < 0.01;
                    bool labelTouchesTop = Math.Abs(lMax.Y - bMax.Y) < 0.01;
                    bool labelTouchesLeft = Math.Abs(lMin.X - bMin.X) < 0.01;
                    bool labelTouchesRight = Math.Abs(lMax.X - bMax.X) < 0.01;

                    double labelHeight = lMax.Y - lMin.Y;
                    double labelWidth = lMax.X - lMin.X;
                    double boxHeight = bMax.Y - bMin.Y;
                    double boxWidth = bMax.X - bMin.X;

                    // Label ở dưới (chiếm strip ngang ở đáy)
                    if (labelTouchesBottom && labelHeight < boxHeight - TOL)
                    {
                        cMinY = lMax.Y;
                    }
                    // Label ở trên
                    else if (labelTouchesTop && labelHeight < boxHeight - TOL)
                    {
                        cMaxY = lMin.Y;
                    }
                    // Label ở trái
                    else if (labelTouchesLeft && labelWidth < boxWidth - TOL)
                    {
                        cMinX = lMax.X;
                    }
                    // Label ở phải
                    else if (labelTouchesRight && labelWidth < boxWidth - TOL)
                    {
                        cMaxX = lMin.X;
                    }
                }
            }
            catch
            {
                // Không có label - dùng box outline
            }

            return new XYZ((cMinX + cMaxX) / 2.0, (cMinY + cMaxY) / 2.0, bMin.Z);
        }

        /// <summary>
        /// Tính tâm CROP của viewport trên sheet DỰA TRÊN mô hình world coordinates.
        ///
        /// Phát hiện quan trọng từ Revit API:
        ///   - Viewport.GetBoxOutline() "excluding the viewport label" → box đã LOẠI label
        ///   - Phần chênh giữa box và crop là do annotations (grids, dimensions...)
        ///     thò ra ngoài crop, KHÔNG PHẢI label. Annotations này có thể bất đối xứng
        ///     giữa Floor Plan và Ceiling Plan → làm lệch box center so với crop center.
        ///
        /// Phương pháp: dùng View.Outline (bounds của view trong paper space - feet).
        /// View.Outline chứa TOÀN BỘ content của view (bao gồm annotations ngoài crop).
        /// Tỉ lệ 1:1 với GetBoxOutline() trên sheet nên ta có thể dùng offset.
        ///
        /// Crop trong paper space có tâm tại (0,0) của view's paper origin.
        /// Map từ paper → sheet: sheet = boxOutlineMin_sheet + (paperPoint - outlineMin_paper)
        /// → crop_center_sheet = boxOutlineMin_sheet + (0 - outlineMin_paper)
        ///                     = boxOutlineMin_sheet - outlineMin_paper
        /// </summary>
        private static XYZ GetCropCenterOnSheet(Viewport vp, View view, double contentW, double contentH)
        {
            Outline box = vp.GetBoxOutline();
            XYZ bMin = box.MinimumPoint;
            XYZ bMax = box.MaximumPoint;

            // Mặc định: box center (fallback)
            double cx = (bMin.X + bMax.X) / 2.0;
            double cy = (bMin.Y + bMax.Y) / 2.0;

            try
            {
                BoundingBoxUV outline = view.Outline;
                if (outline != null)
                {
                    double pMinU = outline.Min.U;
                    double pMinV = outline.Min.V;
                    double pMaxU = outline.Max.U;
                    double pMaxV = outline.Max.V;

                    // Kiểm tra outline valid (không phải all-zero)
                    if (Math.Abs(pMaxU - pMinU) > TOL && Math.Abs(pMaxV - pMinV) > TOL)
                    {
                        // Paper origin (0,0) của view nằm ở đâu trên sheet?
                        // box sheet min tương ứng với outline paper min.
                        double originSheetX = bMin.X - pMinU;
                        double originSheetY = bMin.Y - pMinV;

                        // Crop trong paper space có tâm tại (0, 0) theo Revit convention.
                        // → crop center on sheet = (originSheetX, originSheetY)
                        cx = originSheetX;
                        cy = originSheetY;
                    }
                }
            }
            catch { }

            return new XYZ(cx, cy, bMin.Z);
        }

        /// <summary>
        /// Format outline info for diagnostics
        /// </summary>
        private static string FormatOutline(string label, Outline outline)
        {
            XYZ mn = outline.MinimumPoint;
            XYZ mx = outline.MaximumPoint;
            double w = mx.X - mn.X;
            double h = mx.Y - mn.Y;
            return string.Format("{0}: Min({1:F6},{2:F6}) Max({3:F6},{4:F6}) W={5:F6} H={6:F6}",
                label, mn.X, mn.Y, mx.X, mx.Y, w, h);
        }

        /// <summary>
        /// Căn chỉnh viewport trên sheet.
        /// Scope Box mode: 2 transactions (TransactionGroup) để đảm bảo BoxOutline
        /// và CropBox đồng bộ sau khi gán Scope Box.
        /// Crop Region mode: 1 transaction.
        /// </summary>
        public static int AlignViewportsOnSheets(Document doc, Viewport sourceViewport, IList<Viewport> targetViewports, 
            bool skipCropSync = false, ElementId scopeBoxId = null)
        {
            int alignedCount = 0;
            var diagnostics = new System.Text.StringBuilder();

            var sourceView = doc.GetElement(sourceViewport.ViewId) as ViewPlan;
            if (sourceView == null) return 0;

            if (scopeBoxId != null)
            {
                // =============================================================
                // SCOPE BOX MODE: 2 transactions trong TransactionGroup
                // 
                // VẤN ĐỀ NGHIÊM TRỌNG: Trong 1 transaction duy nhất, sau khi
                // gán Scope Box + doc.Regenerate():
                //   - GetCropInWorldCoords() → trả về kích thước MỚI (scope box)
                //   - GetBoxOutline() → trả về kích thước CŨ (chưa cập nhật)
                // → contentH (mới) ≠ boxH (cũ) → delta SAI → viewport bay xa.
                //
                // GIẢI PHÁP: Transaction 1 gán scope box → COMMIT (Revit cập nhật
                // đầy đủ). Sau đó đọc dữ liệu (tất cả FRESH). Transaction 2 align.
                // =============================================================

                using (var tg = new TransactionGroup(doc, "Align Viewports on Sheets"))
                {
                    tg.Start();

                    // --- Transaction 1: Gán Scope Box + tắt Annotation Crop ---
                    using (var tx1 = new Transaction(doc, "Assign Scope Box"))
                    {
                        tx1.Start();

                        var allViews = new List<ViewPlan> { sourceView };
                        foreach (var targetVp in targetViewports)
                        {
                            if (targetVp.Id == sourceViewport.Id) continue;
                            var tv = doc.GetElement(targetVp.ViewId) as ViewPlan;
                            if (tv != null) allViews.Add(tv);
                        }

                        foreach (var view in allViews)
                        {
                            try
                            {
                                Parameter scopeBoxParam = view.get_Parameter(
                                    BuiltInParameter.VIEWER_VOLUME_OF_INTEREST_CROP);
                                if (scopeBoxParam != null && !scopeBoxParam.IsReadOnly)
                                    scopeBoxParam.Set(scopeBoxId);
                                DisableAnnotationCrop(view);
                            }
                            catch { }
                        }

                        tx1.Commit();
                    }

                    // ============================================================
                    // SAU tx1.Commit(): Revit đã regenerate hoàn toàn.
                    // BoxOutline, BoxCenter, CropBox TẤT CẢ đều FRESH và ĐỒNG BỘ.
                    // ============================================================

                    // Đọc dữ liệu SOURCE (fresh)
                    double srcMinX, srcMinY, srcMaxX, srcMaxY;
                    GetCropInWorldCoords(sourceView, out srcMinX, out srcMinY, out srcMaxX, out srcMaxY);
                    double cropW = srcMaxX - srcMinX;
                    double cropH = srcMaxY - srcMinY;
                    double contentW = cropW / (double)sourceView.Scale;
                    double contentH = cropH / (double)sourceView.Scale;

                    Outline srcBoxOutline = sourceViewport.GetBoxOutline();
                    XYZ srcBoxCenter = sourceViewport.GetBoxCenter();
                    double srcBoxW = srcBoxOutline.MaximumPoint.X - srcBoxOutline.MinimumPoint.X;
                    double srcBoxH = srcBoxOutline.MaximumPoint.Y - srcBoxOutline.MinimumPoint.Y;

                    // Content center dựa trên View.Outline (paper space)
                    XYZ srcCropCenter = GetCropCenterOnSheet(sourceViewport, sourceView, contentW, contentH);
                    double srcContentCX = srcCropCenter.X;
                    double srcContentCY = srcCropCenter.Y;

                    // DEBUG: dump label outline + view outline
                    try
                    {
                        Outline srcLabel = sourceViewport.GetLabelOutline();
                        diagnostics.AppendLine(FormatOutline("LabelOutline", srcLabel));
                    }
                    catch (Exception ex)
                    {
                        diagnostics.AppendLine("LabelOutline: EXCEPTION - " + ex.GetType().Name);
                    }
                    try
                    {
                        BoundingBoxUV vo = sourceView.Outline;
                        if (vo != null)
                        {
                            diagnostics.AppendLine(string.Format(
                                "View.Outline: Min({0:F6},{1:F6}) Max({2:F6},{3:F6}) W={4:F6} H={5:F6}",
                                vo.Min.U, vo.Min.V, vo.Max.U, vo.Max.V,
                                vo.Max.U - vo.Min.U, vo.Max.V - vo.Min.V));
                        }
                    }
                    catch (Exception ex)
                    {
                        diagnostics.AppendLine("View.Outline: EXCEPTION - " + ex.GetType().Name);
                    }

                    diagnostics.AppendLine("=== SOURCE ===");
                    diagnostics.AppendLine(string.Format("View: {0} ({1})", sourceView.Name, sourceView.ViewType));
                    diagnostics.AppendLine(string.Format("Scale: 1:{0}", sourceView.Scale));
                    diagnostics.AppendLine("Mode: Scope Box (2-Transaction, Fresh Data)");
                    diagnostics.AppendLine(string.Format("Content on sheet: W={0:F6} H={1:F6}", contentW, contentH));
                    diagnostics.AppendLine(FormatOutline("BoxOutline", srcBoxOutline));
                    diagnostics.AppendLine(string.Format("BoxCenter: ({0:F6},{1:F6})", srcBoxCenter.X, srcBoxCenter.Y));
                    diagnostics.AppendLine(string.Format("ContentCenter: ({0:F6},{1:F6})", srcContentCX, srcContentCY));
                    diagnostics.AppendLine(string.Format("TitleBarH: {0:F6}", srcBoxH - contentH));
                    diagnostics.AppendLine(string.Format("DATA CHECK: BoxH={0:F6} ContentH={1:F6} Match={2}",
                        srcBoxH, contentH, srcBoxH >= contentH - TOL ? "OK" : "STALE!"));

                    // --- Transaction 2: Align viewports với dữ liệu chính xác ---
                    using (var tx2 = new Transaction(doc, "Align Viewports"))
                    {
                        tx2.Start();

                        foreach (var targetVp in targetViewports)
                        {
                            if (targetVp.Id == sourceViewport.Id) continue;

                            try
                            {
                                var targetView = doc.GetElement(targetVp.ViewId) as ViewPlan;
                                if (targetView == null) continue;

                                // Đọc dữ liệu TARGET (fresh)
                                Outline tgtBoxOutline = targetVp.GetBoxOutline();
                                XYZ tgtBoxCenter = targetVp.GetBoxCenter();

                                double tgtMinXc, tgtMinYc, tgtMaxXc, tgtMaxYc;
                                GetCropInWorldCoords(targetView,
                                    out tgtMinXc, out tgtMinYc, out tgtMaxXc, out tgtMaxYc);
                                double tgtContentW = (tgtMaxXc - tgtMinXc) / (double)targetView.Scale;
                                double tgtContentH = (tgtMaxYc - tgtMinYc) / (double)targetView.Scale;

                                double tgtBoxW = tgtBoxOutline.MaximumPoint.X - tgtBoxOutline.MinimumPoint.X;
                                double tgtBoxH = tgtBoxOutline.MaximumPoint.Y - tgtBoxOutline.MinimumPoint.Y;

                                // Content center dựa trên View.Outline
                                XYZ tgtCropCenter = GetCropCenterOnSheet(targetVp, targetView, tgtContentW, tgtContentH);
                                double tgtContentCX = tgtCropCenter.X;
                                double tgtContentCY = tgtCropCenter.Y;

                                double deltaX = srcContentCX - tgtContentCX;
                                double deltaY = srcContentCY - tgtContentCY;

                                // Apply delta
                                XYZ newCenter = new XYZ(
                                    tgtBoxCenter.X + deltaX,
                                    tgtBoxCenter.Y + deltaY,
                                    tgtBoxCenter.Z);
                                targetVp.SetBoxCenter(newCenter);

                                // Diagnostics
                                diagnostics.AppendLine("");
                                diagnostics.AppendLine("=== TARGET ===");
                                diagnostics.AppendLine(string.Format("View: {0} ({1})", targetView.Name, targetView.ViewType));
                                diagnostics.AppendLine(string.Format("Scale: 1:{0}", targetView.Scale));
                                diagnostics.AppendLine(FormatOutline("BoxOutline", tgtBoxOutline));
                                try
                                {
                                    Outline tgtLabel = targetVp.GetLabelOutline();
                                    diagnostics.AppendLine(FormatOutline("LabelOutline", tgtLabel));
                                }
                                catch (Exception lex)
                                {
                                    diagnostics.AppendLine("LabelOutline: EXCEPTION - " + lex.GetType().Name);
                                }
                                try
                                {
                                    BoundingBoxUV vo = targetView.Outline;
                                    if (vo != null)
                                    {
                                        diagnostics.AppendLine(string.Format(
                                            "View.Outline: Min({0:F6},{1:F6}) Max({2:F6},{3:F6}) W={4:F6} H={5:F6}",
                                            vo.Min.U, vo.Min.V, vo.Max.U, vo.Max.V,
                                            vo.Max.U - vo.Min.U, vo.Max.V - vo.Min.V));
                                    }
                                }
                                catch (Exception vex)
                                {
                                    diagnostics.AppendLine("View.Outline: EXCEPTION - " + vex.GetType().Name);
                                }
                                diagnostics.AppendLine(string.Format("Content: W={0:F6} H={1:F6}", tgtContentW, tgtContentH));
                                diagnostics.AppendLine(string.Format("TitleBarH: {0:F6} (diff from src: {1:F6})",
                                    tgtBoxH - tgtContentH,
                                    (srcBoxH - contentH) - (tgtBoxH - tgtContentH)));
                                diagnostics.AppendLine(string.Format("DATA CHECK: BoxH={0:F6} ContentH={1:F6} Match={2}",
                                    tgtBoxH, tgtContentH, tgtBoxH >= tgtContentH - TOL ? "OK" : "STALE!"));
                                diagnostics.AppendLine(string.Format("ContentCenter: ({0:F6},{1:F6})", tgtContentCX, tgtContentCY));
                                diagnostics.AppendLine(string.Format("Delta: ({0:F6},{1:F6})", deltaX, deltaY));
                                diagnostics.AppendLine(string.Format("BoxCenter: ({0:F6},{1:F6}) -> ({2:F6},{3:F6})",
                                    tgtBoxCenter.X, tgtBoxCenter.Y, newCenter.X, newCenter.Y));

                                alignedCount++;
                            }
                            catch (Autodesk.Revit.Exceptions.InvalidOperationException) { }
                        }

                        tx2.Commit();
                    }

                    tg.Assimilate();
                }
            }
            else
            {
                // =============================================================
                // CROP REGION MODE: 1 transaction (CropBox set trực tiếp nên
                // BoxOutline cập nhật đúng sau Regenerate trong cùng transaction)
                // =============================================================
                double srcMinX, srcMinY, srcMaxX, srcMaxY;
                GetCropInWorldCoords(sourceView, out srcMinX, out srcMinY, out srcMaxX, out srcMaxY);

                diagnostics.AppendLine("=== SOURCE ===");
                diagnostics.AppendLine(string.Format("View: {0} ({1})", sourceView.Name, sourceView.ViewType));
                diagnostics.AppendLine("Mode: Crop Region (Single Transaction)");

                using (var tx = new Transaction(doc, "Align Viewports on Sheets"))
                {
                    tx.Start();

                    if (!skipCropSync)
                    {
                        DisableAnnotationCrop(sourceView);
                        sourceView.CropBoxActive = true;

                        foreach (var targetVp in targetViewports)
                        {
                            if (targetVp.Id == sourceViewport.Id) continue;
                            try
                            {
                                var targetView = doc.GetElement(targetVp.ViewId) as ViewPlan;
                                if (targetView == null) continue;

                                DisableAnnotationCrop(targetView);
                                SetCropFromWorldCoords(targetView, srcMinX, srcMinY, srcMaxX, srcMaxY);
                                targetView.CropBoxVisible = sourceView.CropBoxVisible;
                            }
                            catch (Autodesk.Revit.Exceptions.InvalidOperationException) { }
                        }
                    }

                    doc.Regenerate();

                    double cropW = srcMaxX - srcMinX;
                    double cropH = srcMaxY - srcMinY;
                    double contentW = cropW / (double)sourceView.Scale;
                    double contentH = cropH / (double)sourceView.Scale;

                    Outline srcBoxOutline = sourceViewport.GetBoxOutline();
                    XYZ srcBoxCenter = sourceViewport.GetBoxCenter();

                    foreach (var targetVp in targetViewports)
                    {
                        if (targetVp.Id == sourceViewport.Id) continue;

                        try
                        {
                            var targetView = doc.GetElement(targetVp.ViewId) as ViewPlan;
                            if (targetView == null) continue;

                            Outline tgtBoxOutline = targetVp.GetBoxOutline();
                            XYZ tgtBoxCenter = targetVp.GetBoxCenter();

                            // BoxCenter copy đơn giản cho Crop Region mode
                            // (CropBox đã sync nên cùng content size → BoxCenter copy đủ chính xác)
                            double deltaX = srcBoxCenter.X - tgtBoxCenter.X;
                            double deltaY = srcBoxCenter.Y - tgtBoxCenter.Y;

                            diagnostics.AppendLine(string.Format("Delta: ({0:F6}, {1:F6})", deltaX, deltaY));

                            XYZ newCenter = new XYZ(
                                tgtBoxCenter.X + deltaX,
                                tgtBoxCenter.Y + deltaY,
                                tgtBoxCenter.Z);
                            targetVp.SetBoxCenter(newCenter);

                            alignedCount++;
                        }
                        catch (Autodesk.Revit.Exceptions.InvalidOperationException) { }
                    }

                    tx.Commit();
                }
            }

            return alignedCount;
        }
    }

    public class ViewportInfo
    {
        public Viewport Viewport { get; set; }
        public ViewPlan View { get; set; }
        public ViewSheet Sheet { get; set; }
    }
}
