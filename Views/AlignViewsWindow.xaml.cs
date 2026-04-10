using System.Windows;
using Align.ViewModels;

namespace Align.Views
{
    public partial class AlignViewsWindow : Window
    {
        public AlignViewsViewModel ViewModel { get; private set; }

        public bool UserConfirmed { get; private set; }

        public AlignViewsWindow(AlignViewsViewModel viewModel)
        {
            InitializeComponent();
            ViewModel = viewModel;
            DataContext = ViewModel;
        }

        private void OnAlignClick(object sender, RoutedEventArgs e)
        {
            // Kiểm tra scope box
            if (ViewModel.SelectedScopeBox == null)
            {
                MessageBox.Show("Vui lòng chọn một Scope Box.",
                    "Thiếu thông tin", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Kiểm tra source viewport (radio button "Gốc")
            if (ViewModel.GetSourceViewport() == null)
            {
                MessageBox.Show("Vui lòng tick radio button \"Gốc\" để chọn viewport làm chuẩn.",
                    "Thiếu thông tin", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            // Kiểm tra có viewport nào được chọn không
            var allSelected = ViewModel.GetAllSelectedViewports();
            if (allSelected.Count == 0)
            {
                MessageBox.Show("Vui lòng chọn ít nhất một tầng và ghép cặp viewport để căn chỉnh.",
                    "Thiếu thông tin", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            UserConfirmed = true;
            DialogResult = true;
            Close();
        }

        private void OnCancelClick(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}
