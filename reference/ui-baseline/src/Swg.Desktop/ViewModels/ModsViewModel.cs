using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using System.Windows.Input;
using Swg.Desktop.Infrastructure;
using Swg.Desktop.Models;
using Swg.Desktop.Services;

namespace Swg.Desktop.ViewModels;

public sealed class StateChip : ObservableObject
{
    private bool _isActive;

    public string Label { get; init; } = "";
    public string Key { get; init; } = "";
    public int Count { get; init; }
    public string CountText => Count.ToString("N0");

    public bool IsActive
    {
        get => _isActive;
        set => SetProperty(ref _isActive, value);
    }
}

public sealed class ModsViewModel : ObservableObject
{
    private readonly IReadOnlyList<ModEntry> _all;
    private string _searchText = "";
    private string _stateFilter = "";
    private bool _onlyMultiCopy;
    private ModEntry? _selectedMod;

    public ModsViewModel()
    {
        _all = MockData.BuildMods();

        View = CollectionViewSource.GetDefaultView(_all);
        View.Filter = FilterPredicate;

        Chips = new ObservableCollection<StateChip>
        {
            new() { Label = "全部", Key = "", Count = _all.Count, IsActive = true },
            new() { Label = "已保护", Key = "Protected", Count = _all.Count(m => m.State == ModState.Protected) },
            new() { Label = "待验证", Key = "Pending", Count = _all.Count(m => m.State == ModState.Pending) },
            new() { Label = "被改动", Key = "Modified", Count = _all.Count(m => m.State == ModState.Modified) },
            new() { Label = "缺失", Key = "Missing", Count = _all.Count(m => m.State == ModState.Missing) },
            new() { Label = "冲突", Key = "Conflict", Count = _all.Count(m => m.State == ModState.Conflict) }
        };

        SelectChipCommand = new RelayCommand(p =>
        {
            if (p is not StateChip chip) return;
            foreach (var c in Chips) c.IsActive = ReferenceEquals(c, chip);
            _stateFilter = chip.Key;
            RefreshView();
        });

        ClearFiltersCommand = new RelayCommand(() =>
        {
            SearchText = "";
            _stateFilter = "";
            OnlyMultiCopy = false;
            foreach (var c in Chips) c.IsActive = c.Key == "";
            RefreshView();
        });

        RefreshCommand = new RelayCommand(RefreshView);

        StateOptions = new ObservableCollection<string> { "全部状态", "已保护", "待验证", "被改动", "缺失", "冲突" };
        _selectedState = StateOptions[0];

        View.Refresh();
    }

    public ICollectionView View { get; }
    public ObservableCollection<StateChip> Chips { get; }
    public ObservableCollection<string> StateOptions { get; }
    public ICommand SelectChipCommand { get; }
    public ICommand ClearFiltersCommand { get; }
    public ICommand RefreshCommand { get; }

    private string _selectedState;
    public string SelectedState
    {
        get => _selectedState;
        set
        {
            if (!SetProperty(ref _selectedState, value)) return;
            _stateFilter = value switch
            {
                "已保护" => "Protected",
                "待验证" => "Pending",
                "被改动" => "Modified",
                "缺失" => "Missing",
                "冲突" => "Conflict",
                _ => ""
            };
            foreach (var c in Chips) c.IsActive = c.Key == _stateFilter;
            RefreshView();
        }
    }

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                RefreshView();
                OnPropertyChanged(nameof(FilterSummary));
            }
        }
    }

    public bool OnlyMultiCopy
    {
        get => _onlyMultiCopy;
        set
        {
            if (SetProperty(ref _onlyMultiCopy, value))
            {
                RefreshView();
                OnPropertyChanged(nameof(FilterSummary));
            }
        }
    }

    public ModEntry? SelectedMod
    {
        get => _selectedMod;
        set => SetProperty(ref _selectedMod, value);
    }

    public int VisibleCount => View.Cast<object>().Count();
    public int TotalCount => _all.Count;

    public string CountSummary => $"共 {TotalCount:N0} 个模组 · 当前显示 {VisibleCount:N0} 个";

    public string FilterSummary
    {
        get
        {
            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(_searchText)) parts.Add($"关键字 “{_searchText}”");
            if (!string.IsNullOrEmpty(_stateFilter)) parts.Add($"状态 {Chips.First(c => c.Key == _stateFilter).Label}");
            if (_onlyMultiCopy) parts.Add("仅多副本");
            return parts.Count == 0 ? "无筛选条件" : string.Join(" · ", parts);
        }
    }

    private bool FilterPredicate(object obj)
    {
        if (obj is not ModEntry m) return false;

        if (!string.IsNullOrWhiteSpace(_searchText))
        {
            var hit = m.Name.Contains(_searchText, StringComparison.OrdinalIgnoreCase)
                      || m.Author.Contains(_searchText, StringComparison.OrdinalIgnoreCase)
                      || m.WorkshopId.Contains(_searchText, StringComparison.OrdinalIgnoreCase)
                      || m.Game.Contains(_searchText, StringComparison.OrdinalIgnoreCase);
            if (!hit) return false;
        }

        if (!string.IsNullOrEmpty(_stateFilter) && m.State.ToString() != _stateFilter) return false;
        if (_onlyMultiCopy && !m.HasCopies) return false;
        return true;
    }

    private void RefreshView()
    {
        View.Refresh();
        OnPropertyChanged(nameof(VisibleCount));
        OnPropertyChanged(nameof(CountSummary));
        OnPropertyChanged(nameof(FilterSummary));
    }
}
