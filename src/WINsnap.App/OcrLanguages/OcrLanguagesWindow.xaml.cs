using System.Windows;

namespace WINsnap.App.OcrLanguages;

public partial class OcrLanguagesWindow : Window
{
    public OcrLanguagesWindow(OcrLanguagesViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
        Activated += (_, _) => viewModel.Refresh(); // ao voltar da instalação
    }
}
