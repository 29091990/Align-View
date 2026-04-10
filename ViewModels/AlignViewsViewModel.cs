using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using Align.Models;
using Align.Services;
using Autodesk.Revit.DB;

namespace Align.ViewModels
{
    public class AlignViewsViewModel : INotifyPropertyChanged
    {
        private ScopeBoxItem _selectedScopeBox;

        public ObservableCollection<LevelPairModel> LevelPairs { get; } = new ObservableCollection<LevelPairModel>();

        public ObservableCollection<ScopeBoxItem> ScopeBoxes { get; } = new ObservableCollection<ScopeBoxItem>();

        public ScopeBoxItem SelectedScopeBox
        {
            get { return _selectedScopeBox; }
            set { _selectedScopeBox = value; OnPropertyChanged(); }
        }

        /// <summary>
        /// Lấy viewport gốc đang được chọn qua radio button "Gốc" trong DataGrid
        /// </summary>
        public ViewportOption GetSourceViewport()
        {
            foreach (var pair in LevelPairs)
            {
                if (pair.IsFloorSource && pair.SelectedFloorPlan != null && !pair.SelectedFloorPlan.IsNone)
                    return pair.SelectedFloorPlan;
                if (pair.IsCeilingSource && pair.SelectedCeilingPlan != null && !pair.SelectedCeilingPlan.IsNone)
                    return pair.SelectedCeilingPlan;
            }
            return null;
        }

        /// <summary>
        /// Tên viewport gốc đang chọn (hiển thị trên status bar)
        /// </summary>
        public string SourceDisplayText
        {
            get
            {
                var src = GetSourceViewport();
                return src != null ? string.Format("Gốc: {0}", src.ViewName) : "Chưa chọn viewport gốc";
            }
        }

        public string StatusText
        {
            get
            {
                int selectedLevels = LevelPairs.Count(lp => lp.IsSelected);
                int totalVps = LevelPairs.Where(lp => lp.IsSelected).Sum(lp =>
                    (lp.SelectedFloorPlan != null && !lp.SelectedFloorPlan.IsNone ? 1 : 0) +
                    (lp.SelectedCeilingPlan != null && !lp.SelectedCeilingPlan.IsNone ? 1 : 0));
                return string.Format("Đã chọn: {0} tầng | Tổng viewports: {1} | {2}",
                    selectedLevels, totalVps, SourceDisplayText);
            }
        }

        public ICommand AutoPairCommand { get; }
        public ICommand SelectAllCommand { get; }
        public ICommand SelectNoneCommand { get; }

        public AlignViewsViewModel()
        {
            AutoPairCommand = new RelayCommand(o => AutoPair());
            SelectAllCommand = new RelayCommand(o => SetAllSelection(true));
            SelectNoneCommand = new RelayCommand(o => SetAllSelection(false));
        }

        public void LoadViewports(Document doc)
        {
            LevelPairs.Clear();
            ScopeBoxes.Clear();

            var vpInfos = ViewportAlignmentService.GetPlanViewports(doc);

            // Group viewports by level
            var levelGroups = vpInfos
                .Where(v => v.View.GenLevel != null)
                .GroupBy(v => v.View.GenLevel.Id)
                .OrderBy(g => g.First().View.GenLevel.Elevation);

            foreach (var group in levelGroups)
            {
                var level = group.First().View.GenLevel;
                var pair = new LevelPairModel
                {
                    LevelName = level.Name,
                    LevelElevation = level.Elevation,
                    IsSelected = false
                };

                // Add (None) option first
                pair.FloorPlanOptions.Add(ViewportOption.None);
                pair.CeilingPlanOptions.Add(ViewportOption.None);

                foreach (var info in group.OrderBy(v => v.Sheet.SheetNumber))
                {
                    var option = new ViewportOption
                    {
                        ViewportId = info.Viewport.Id,
                        ViewId = info.View.Id,
                        ViewName = info.View.Name,
                        SheetNumber = info.Sheet.SheetNumber,
                        SheetName = info.Sheet.Name,
                        IsNone = false
                    };

                    if (info.View.ViewType == ViewType.FloorPlan)
                        pair.FloorPlanOptions.Add(option);
                    else if (info.View.ViewType == ViewType.CeilingPlan)
                        pair.CeilingPlanOptions.Add(option);
                }

                // Default: ưu tiên view có tên chứa tên tầng (vd: "First Floor" cho level "First Floor")
                pair.SelectedFloorPlan = BestMatch(pair.FloorPlanOptions, pair.LevelName);
                pair.SelectedCeilingPlan = BestMatch(pair.CeilingPlanOptions, pair.LevelName);

                // Khi row này được chọn làm source → clear tất cả row khác
                pair.SourceChanged += OnSourceChanged;

                // Subscribe to changes to update status
                pair.PropertyChanged += (s, e) =>
                {
                    if (e.PropertyName == "IsSelected" || e.PropertyName == "SelectedFloorPlan"
                        || e.PropertyName == "SelectedCeilingPlan"
                        || e.PropertyName == "IsFloorSource" || e.PropertyName == "IsCeilingSource")
                    {
                        OnPropertyChanged("StatusText");
                    }
                };

                LevelPairs.Add(pair);
            }

            // Load Scope Boxes
            var scopeBoxElements = ScopeBoxService.GetAllScopeBoxes(doc);
            foreach (var sb in scopeBoxElements.OrderBy(e => e.Name))
            {
                ScopeBoxes.Add(new ScopeBoxItem { Id = sb.Id, Name = sb.Name });
            }
            if (ScopeBoxes.Count > 0)
                SelectedScopeBox = ScopeBoxes[0];

            OnPropertyChanged("StatusText");
        }

        /// <summary>
        /// Khi 1 row được chọn làm source → clear tất cả row khác
        /// </summary>
        private void OnSourceChanged(LevelPairModel sourceRow, bool isFloor)
        {
            foreach (var pair in LevelPairs)
            {
                if (pair != sourceRow)
                {
                    pair.ClearSourceSilent();
                }
            }
            OnPropertyChanged("StatusText");
        }

        /// <summary>
        /// Tự động ghép cặp: chọn viewport đầu tiên cho mỗi tầng.
        /// Chọn Floor Plan đầu tiên làm gốc (ưu tiên view có tên phù hợp nhất).
        /// </summary>
        private void AutoPair()
        {
            bool sourceSet = false;

            foreach (var pair in LevelPairs)
            {
                // Auto-select: ưu tiên view có tên chứa tên tầng
                pair.SelectedFloorPlan = BestMatch(pair.FloorPlanOptions, pair.LevelName);
                pair.SelectedCeilingPlan = BestMatch(pair.CeilingPlanOptions, pair.LevelName);

                // Select levels that have at least one viewport
                pair.IsSelected = (pair.SelectedFloorPlan != null && !pair.SelectedFloorPlan.IsNone)
                               || (pair.SelectedCeilingPlan != null && !pair.SelectedCeilingPlan.IsNone);

                // Chọn Floor Plan đầu tiên tìm được làm gốc
                if (!sourceSet && pair.SelectedFloorPlan != null && !pair.SelectedFloorPlan.IsNone)
                {
                    pair.IsFloorSource = true;
                    sourceSet = true;
                }
            }

            OnPropertyChanged("StatusText");
        }

        /// <summary>
        /// Chọn viewport phù hợp nhất cho 1 tầng:
        /// 1. Ưu tiên view có tên chứa tên tầng (case-insensitive)
        /// 2. Fallback: chọn option đầu tiên (skip None)
        /// 3. Nếu không có: trả về None
        /// </summary>
        private static ViewportOption BestMatch(ObservableCollection<ViewportOption> options, string levelName)
        {
            if (options.Count <= 1) return options[0]; // chỉ có (None)

            // Ưu tiên view có tên chứa tên tầng
            var match = options.FirstOrDefault(o =>
                !o.IsNone && o.ViewName.IndexOf(levelName, StringComparison.OrdinalIgnoreCase) >= 0);
            if (match != null) return match;

            // Fallback: first non-None
            return options[1];
        }

        private void SetAllSelection(bool selected)
        {
            foreach (var pair in LevelPairs)
            {
                pair.IsSelected = selected;
            }
            OnPropertyChanged("StatusText");
        }

        /// <summary>
        /// Lấy tất cả viewport đã chọn (cả floor và ceiling từ các rows selected)
        /// </summary>
        public IList<ViewportOption> GetAllSelectedViewports()
        {
            var result = new List<ViewportOption>();
            foreach (var pair in LevelPairs.Where(lp => lp.IsSelected))
            {
                if (pair.SelectedFloorPlan != null && !pair.SelectedFloorPlan.IsNone)
                    result.Add(pair.SelectedFloorPlan);
                if (pair.SelectedCeilingPlan != null && !pair.SelectedCeilingPlan.IsNone)
                    result.Add(pair.SelectedCeilingPlan);
            }
            return result;
        }

        public event PropertyChangedEventHandler PropertyChanged;

        protected void OnPropertyChanged([CallerMemberName] string name = null)
        {
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
        }
    }

    public class RelayCommand : ICommand
    {
        private readonly Action<object> _execute;
        private readonly Predicate<object> _canExecute;

        public RelayCommand(Action<object> execute, Predicate<object> canExecute = null)
        {
            _execute = execute;
            _canExecute = canExecute;
        }

        public bool CanExecute(object parameter)
        {
            return _canExecute == null || _canExecute(parameter);
        }

        public void Execute(object parameter)
        {
            _execute(parameter);
        }

        public event EventHandler CanExecuteChanged
        {
            add { CommandManager.RequerySuggested += value; }
            remove { CommandManager.RequerySuggested -= value; }
        }
    }
}
