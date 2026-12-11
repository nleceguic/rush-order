using CommunityToolkit.Mvvm.ComponentModel;

namespace RushOrder.Desktop.Avalonia.ViewModels.Settings;

/// <summary>A kitchen station being edited.</summary>
public sealed partial class StationEditViewModel : ObservableObject
{
    private readonly Action _edited;

    [ObservableProperty] private string _name;

    /// <summary>Null until it is saved.</summary>
    public Guid? Id { get; }
    public IReadOnlyList<CategoryChoiceViewModel> Categories { get; }
    public IReadOnlyList<Guid> CategoryIds => [.. Categories.Where(c => c.IsChecked).Select(c => c.Id)];

    public StationEditViewModel(Guid? id, string name, IReadOnlyList<CategoryChoiceViewModel> categories, Action edited)
    {
        Id = id;
        _name = name;
        Categories = categories;
        _edited = edited;
    }

    partial void OnNameChanged(string value) => _edited();
}

public sealed partial class CategoryChoiceViewModel : ObservableObject
{
    private readonly Action _edited;

    [ObservableProperty] private bool _isChecked;

    public Guid Id { get; }
    public string Name { get; }

    public CategoryChoiceViewModel(Guid id, string name, bool isChecked, Action edited)
    {
        Id = id;
        Name = name;
        _isChecked = isChecked;
        _edited = edited;
    }

    partial void OnIsCheckedChanged(bool value) => _edited();
}
