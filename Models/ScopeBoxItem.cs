using Autodesk.Revit.DB;

namespace Align.Models
{
    public class ScopeBoxItem
    {
        public ElementId Id { get; set; } = ElementId.InvalidElementId;
        public string Name { get; set; } = string.Empty;

        public override string ToString()
        {
            return Name;
        }
    }
}
