using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using Autodesk.Revit.DB;

namespace Align.Models
{
    /// <summary>
    /// Một hàng trong bảng ghép cặp — đại diện cho 1 tầng (Level).
    /// Mỗi tầng có thể có Floor Plan và/hoặc Ceiling Plan.
    /// </summary>
    public class LevelPairModel : INotifyPropertyChanged
    {
        private bool _isSelected;
        private ViewportOption _selectedFloorPlan;
        private ViewportOption _selectedCeilingPlan;
        private bool _isFloorSource;
        private bool _isCeilingSource;

        /// <summary>
        /// Event để thông báo ViewModel clear các source khác khi row này được chọn làm source
        /// </summary>
        public event Action<LevelPairModel, bool> SourceChanged;

        public string LevelName { get; set; } = string.Empty;
        public double LevelElevation { get; set; }

        public bool IsSelected
        {
            get { return _isSelected; }
            set { _isSelected = value; OnPropertyChanged(); }
        }

        /// <summary>
        /// Danh sách các Floor Plan viewport có trên tầng này
        /// </summary>
        public ObservableCollection<ViewportOption> FloorPlanOptions { get; }
            = new ObservableCollection<ViewportOption>();

        /// <summary>
        /// Danh sách các Ceiling Plan viewport có trên tầng này
        /// </summary>
        public ObservableCollection<ViewportOption> CeilingPlanOptions { get; }
            = new ObservableCollection<ViewportOption>();

        /// <summary>
        /// Floor Plan đang chọn cho tầng này
        /// </summary>
        public ViewportOption SelectedFloorPlan
        {
            get { return _selectedFloorPlan; }
            set { _selectedFloorPlan = value; OnPropertyChanged(); OnPropertyChanged("FloorSheetInfo"); }
        }

        /// <summary>
        /// Ceiling Plan đang chọn cho tầng này
        /// </summary>
        public ViewportOption SelectedCeilingPlan
        {
            get { return _selectedCeilingPlan; }
            set { _selectedCeilingPlan = value; OnPropertyChanged(); OnPropertyChanged("CeilingSheetInfo"); }
        }

        /// <summary>
        /// Đánh dấu Floor Plan của tầng này là viewport gốc
        /// </summary>
        public bool IsFloorSource
        {
            get { return _isFloorSource; }
            set
            {
                if (_isFloorSource == value) return;
                _isFloorSource = value;
                if (value) _isCeilingSource = false;
                OnPropertyChanged();
                OnPropertyChanged("IsCeilingSource");
                if (value) SourceChanged?.Invoke(this, true);
            }
        }

        /// <summary>
        /// Đánh dấu Ceiling Plan của tầng này là viewport gốc
        /// </summary>
        public bool IsCeilingSource
        {
            get { return _isCeilingSource; }
            set
            {
                if (_isCeilingSource == value) return;
                _isCeilingSource = value;
                if (value) _isFloorSource = false;
                OnPropertyChanged();
                OnPropertyChanged("IsFloorSource");
                if (value) SourceChanged?.Invoke(this, false);
            }
        }

        /// <summary>
        /// Clear source flags mà không trigger event (dùng khi row khác được chọn làm source)
        /// </summary>
        public void ClearSourceSilent()
        {
            _isFloorSource = false;
            _isCeilingSource = false;
            OnPropertyChanged("IsFloorSource");
            OnPropertyChanged("IsCeilingSource");
        }

        public string FloorSheetInfo
        {
            get
            {
                if (SelectedFloorPlan == null || SelectedFloorPlan.IsNone) return "";
                return SelectedFloorPlan.SheetNumber;
            }
        }

        public string CeilingSheetInfo
        {
            get
            {
                if (SelectedCeilingPlan == null || SelectedCeilingPlan.IsNone) return "";
                return SelectedCeilingPlan.SheetNumber;
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    /// <summary>
    /// Một lựa chọn viewport trong ComboBox — hoặc "(None)" hoặc viewport cụ thể
    /// </summary>
    public class ViewportOption
    {
        public static ViewportOption None { get; } = new ViewportOption
        {
            ViewportId = ElementId.InvalidElementId,
            ViewName = "(None)",
            SheetNumber = "",
            IsNone = true
        };

        public ElementId ViewportId { get; set; } = ElementId.InvalidElementId;
        public ElementId ViewId { get; set; } = ElementId.InvalidElementId;
        public string ViewName { get; set; } = string.Empty;
        public string SheetNumber { get; set; } = string.Empty;
        public string SheetName { get; set; } = string.Empty;
        public bool IsNone { get; set; }

        public override string ToString()
        {
            return ViewName;
        }
    }
}
