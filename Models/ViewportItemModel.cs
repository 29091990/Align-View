using System.ComponentModel;
using System.Runtime.CompilerServices;
using Autodesk.Revit.DB;

namespace Align.Models
{
    public class ViewportItemModel : INotifyPropertyChanged
    {
        private bool _isSelected;

        public ElementId ViewportId { get; set; } = ElementId.InvalidElementId;
        public ElementId ViewId { get; set; } = ElementId.InvalidElementId;
        public ElementId SheetId { get; set; } = ElementId.InvalidElementId;
        public string ViewName { get; set; } = string.Empty;
        public string SheetNumber { get; set; } = string.Empty;
        public string SheetName { get; set; } = string.Empty;
        public string LevelName { get; set; } = string.Empty;
        public ViewType ViewType { get; set; }

        public bool IsSelected
        {
            get { return _isSelected; }
            set { _isSelected = value; OnPropertyChanged(); }
        }

        public string DisplayName
        {
            get
            {
                string viewTypeName = ViewType == ViewType.FloorPlan ? "Floor Plan" : "Ceiling Plan";
                return string.Format("{0} - {1} - {2}  [Sheet: {3} - {4}]",
                    LevelName, viewTypeName, ViewName, SheetNumber, SheetName);
            }
        }

        public string ShortDisplayName
        {
            get
            {
                return string.Format("{0}  •  {1}  [Sheet: {2}]",
                    LevelName, ViewName, SheetNumber);
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
