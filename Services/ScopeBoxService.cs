using System;
using System.Collections.Generic;
using System.Linq;
using Autodesk.Revit.DB;

namespace Align.Services
{
    public static class ScopeBoxService
    {
        public static IList<Element> GetAllScopeBoxes(Document doc)
        {
            return new FilteredElementCollector(doc)
                .OfCategory(BuiltInCategory.OST_VolumeOfInterest)
                .WhereElementIsNotElementType()
                .ToList();
        }

        public static int AssignScopeBox(Document doc, ViewPlan sourceView, IList<ViewPlan> targetViews, ElementId scopeBoxId = null)
        {
            int alignedCount = 0;

            ElementId assignId = scopeBoxId ?? GetScopeBoxId(sourceView);

            if (assignId == ElementId.InvalidElementId)
                return 0;

            using (var tx = new Transaction(doc, "Assign Scope Box"))
            {
                tx.Start();

                foreach (var targetView in targetViews)
                {
                    if (targetView.Id == sourceView.Id)
                        continue;

                    try
                    {
                        Parameter scopeBoxParam = targetView.get_Parameter(
                            BuiltInParameter.VIEWER_VOLUME_OF_INTEREST_CROP);

                        if (scopeBoxParam != null && !scopeBoxParam.IsReadOnly)
                        {
                            scopeBoxParam.Set(assignId);
                            alignedCount++;
                        }
                    }
                    catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                    {
                    }
                }

                tx.Commit();
            }

            return alignedCount;
        }

        public static ElementId GetScopeBoxId(ViewPlan view)
        {
            Parameter param = view.get_Parameter(
                BuiltInParameter.VIEWER_VOLUME_OF_INTEREST_CROP);

            if (param != null)
                return param.AsElementId();

            return ElementId.InvalidElementId;
        }
    }
}
