using System;
using System.Collections.Generic;
using Autodesk.Revit.DB;

namespace Align.Services
{
    public static class ViewAlignmentService
    {
        public static int AlignCropRegions(Document doc, ViewPlan sourceView, IList<ViewPlan> targetViews)
        {
            int alignedCount = 0;
            BoundingBoxXYZ sourceCrop = sourceView.CropBox;

            using (var tx = new Transaction(doc, "Align Crop Regions"))
            {
                tx.Start();

                foreach (var targetView in targetViews)
                {
                    if (targetView.Id == sourceView.Id)
                        continue;

                    try
                    {
                        BoundingBoxXYZ targetCrop = targetView.CropBox;

                        var newCrop = new BoundingBoxXYZ();
                        newCrop.Min = new XYZ(sourceCrop.Min.X, sourceCrop.Min.Y, targetCrop.Min.Z);
                        newCrop.Max = new XYZ(sourceCrop.Max.X, sourceCrop.Max.Y, targetCrop.Max.Z);
                        newCrop.Transform = sourceCrop.Transform;

                        targetView.CropBox = newCrop;
                        targetView.CropBoxActive = true;
                        targetView.CropBoxVisible = sourceView.CropBoxVisible;

                        alignedCount++;
                    }
                    catch (Autodesk.Revit.Exceptions.InvalidOperationException)
                    {
                    }
                }

                tx.Commit();
            }

            return alignedCount;
        }
    }
}
