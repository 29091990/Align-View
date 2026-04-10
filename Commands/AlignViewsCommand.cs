using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;
using Align.Models;
using Align.Services;
using Align.ViewModels;
using Align.Views;

namespace Align.Commands
{
    [Transaction(TransactionMode.Manual)]
    [Regeneration(RegenerationOption.Manual)]
    public class AlignViewsCommand : IExternalCommand
    {
        public Result Execute(ExternalCommandData commandData, ref string message, ElementSet elements)
        {
            try
            {
                UIDocument uidoc = commandData.Application.ActiveUIDocument;
                Document doc = uidoc.Document;

                var viewModel = new AlignViewsViewModel();
                viewModel.LoadViewports(doc);

                if (viewModel.LevelPairs.Count == 0)
                {
                    TaskDialog.Show("Align Views",
                        "Không tìm thấy Viewport (Floor Plan / Ceiling Plan) nào trên Sheet.");
                    return Result.Cancelled;
                }

                var window = new AlignViewsWindow(viewModel);
                window.ShowDialog();

                if (!window.UserConfirmed)
                    return Result.Cancelled;

                // Source viewport (từ radio button "Gốc" trong DataGrid)
                var sourceOption = viewModel.GetSourceViewport();
                if (sourceOption == null)
                {
                    TaskDialog.Show("Align Views", "Chưa chọn viewport gốc. Hãy tick radio button \"Gốc\" cho view cần làm chuẩn.");
                    return Result.Cancelled;
                }

                var sourceViewport = doc.GetElement(sourceOption.ViewportId) as Viewport;
                if (sourceViewport == null)
                {
                    TaskDialog.Show("Error", "Không tìm thấy viewport gốc.");
                    return Result.Failed;
                }

                // Tất cả viewports đã chọn
                var allSelected = viewModel.GetAllSelectedViewports();
                var targetViewports = allSelected
                    .Select(opt => doc.GetElement(opt.ViewportId) as Viewport)
                    .Where(vp => vp != null)
                    .ToList();

                if (targetViewports.Count == 0)
                {
                    TaskDialog.Show("Align Views", "Không có viewport nào để căn chỉnh.");
                    return Result.Cancelled;
                }

                // Align viewport positions
                ElementId scopeBoxId = viewModel.SelectedScopeBox != null
                    ? viewModel.SelectedScopeBox.Id
                    : null;

                int alignedCount = ViewportAlignmentService.AlignViewportsOnSheets(
                    doc, sourceViewport, targetViewports,
                    skipCropSync: scopeBoxId != null,
                    scopeBoxId: scopeBoxId);

                // Kết quả
                int selectedLevels = viewModel.LevelPairs.Count(lp => lp.IsSelected);
                TaskDialog.Show("Align Views",
                    string.Format("Đã căn chỉnh thành công {0} viewport(s) trên {1} tầng.\nScope Box: {2}\nViewport gốc: {3}",
                        alignedCount, selectedLevels,
                        viewModel.SelectedScopeBox != null ? viewModel.SelectedScopeBox.Name : "(None)",
                        sourceOption.ViewName));

                return Result.Succeeded;
            }
            catch (Exception ex)
            {
                message = ex.Message;
                return Result.Failed;
            }
        }
    }
}
