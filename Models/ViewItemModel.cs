using System.ComponentModel;
using System.Runtime.CompilerServices;
using Autodesk.Revit.DB;

namespace Align.Models
{
    public class ViewItemModel : INotifyPropertyChanged
    {
        private bool _isSelected;

        public ElementId ViewId { get; set; } = ElementId.InvalidElementId;
        public string ViewName { get; set; } = string.Empty;
        public string LevelName { get; set; } = string.Empty;
        public ViewType ViewType { get; set; }

        public bool IsSelected
        {
            get { return _isSelected; }
            set { _isSelected = value; OnPropertyChanged(); }
        }

        public string DisplayName
        {
            get { return string.Format("{0} - {1}  [{2}]", LevelName, ViewTypeName, ViewName); }
        }

        public string ViewTypeName
        {
            get { return ViewType == ViewType.FloorPlan ? "Floor Plan" : "Ceiling Plan"; }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }
}
