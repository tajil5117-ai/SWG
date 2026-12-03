using System.Collections.ObjectModel;
using Swg.Application.Abstractions;
using Swg.Presentation.Wpf.Infrastructure;

namespace Swg.Presentation.Wpf.ViewModels;

public sealed class ModsViewModel(ILibraryQuery query) : ObservableObject
{
    private const int PageSize = 5000;

    private readonly List<ModRowViewModel> _all = [];
    private bool _loaded;
    private bool _busy;
    private string _filter = "all";
    private string _search = string.Empty;
    private string _countText = "尚未加载";

    public ObservableCollection<ModRowViewModel> Rows { get; } = [];

    public string Search
    {
        get => _search;
        set
        {
            if (SetProperty(ref _search, value))
            {
                ApplyFilter();
            }
        }
    }

    public string Filter
    {
        get => _filter;
        set
        {
            if (SetProperty(ref _filter, value))
            {
                ApplyFilter();
            }
        }
    }

    public string CountText { get => _countText; private set => SetProperty(ref _countText, value); }

    public bool IsBusy { get => _busy; private set => SetProperty(ref _busy, value); }

    public async Task EnsureLoadedAsync(CancellationToken cancellationToken = default)
    {
        if (_loaded)
        {
            return;
        }

        IsBusy = true;
        try
        {
            _all.Clear();
            foreach (var row in await query.ListModsAsync(PageSize, 0, cancellationToken).ConfigureAwait(true))
            {
                _all.Add(new ModRowViewModel(row));
            }

            _loaded = true;
            ApplyFilter();
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ApplyFilter()
    {
        var filtered = _all.Where(row => row.Matches(_filter, _search)).ToList();
        Rows.Clear();
        foreach (var row in filtered)
        {
            Rows.Add(row);
        }

        CountText = _all.Count == 0
            ? "资料库是空的"
            : $"显示 {filtered.Count} / 已加载 {_all.Count} 个模组";
    }
}
