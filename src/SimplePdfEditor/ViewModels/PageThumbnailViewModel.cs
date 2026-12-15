using Com.Mark.SimplePdfEditor.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.UI.Xaml.Media.Imaging;

namespace Com.Mark.SimplePdfEditor.ViewModels;

public sealed partial class PageThumbnailViewModel : ObservableObject
{
    public PageThumbnailViewModel(PdfPageModel model, int pageNumber)
    {
        Model = model;
        PageNumber = pageNumber;
    }

    public PdfPageModel Model { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageLabel))]
    public partial int PageNumber { get; set; }

    [ObservableProperty]
    public partial BitmapImage? ThumbnailImage { get; set; }

    public int RotationDegrees => Model.RotationDegrees;

    public bool IsBlankPage => Model.IsBlankPage;

    public string PageLabel => $"第 {PageNumber} 頁";

    public void NotifyRotationChanged()
    {
        OnPropertyChanged(nameof(RotationDegrees));
    }
}
