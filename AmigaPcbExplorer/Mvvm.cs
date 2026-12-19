using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows.Input;
using System.Windows.Media;

namespace AmigaPcbExplorer;

// Minimal MVVM plumbing: no NuGet packages, just the interfaces WPF bindings
// need. The app keeps its offline, zero-dependency build.

public abstract class ObservableObject : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler PropertyChanged;

    protected bool Set<T>(ref T field, T value, [CallerMemberName] string propertyName = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value)) return false;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
        return true;
    }

    protected void Raise(string propertyName) =>
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

public class RelayCommand : ICommand
{
    readonly Action<object> _execute;
    readonly Func<object, bool> _canExecute;

    public RelayCommand(Action<object> execute, Func<object, bool> canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public event EventHandler CanExecuteChanged
    {
        add { CommandManager.RequerySuggested += value; }
        remove { CommandManager.RequerySuggested -= value; }
    }

    public bool CanExecute(object parameter) => _canExecute == null || _canExecute(parameter);
    public void Execute(object parameter) => _execute(parameter);
}

// One highlighted trace group: a net plus the contrasting colour it draws with.
public class HighlightGroup
{
    public string Net { get; }
    public Color Color { get; }

    public HighlightGroup(string net, Color color) { Net = net; Color = color; }
}

// A layer checkbox row in the view model: the board layer it represents, its
// colour for the label, and the persisted-free checkbox state.
public class LayerVm : ObservableObject
{
    public string Name { get; set; }
    public Color Color { get; set; }
    public Brush Brush { get; set; }

    bool _visible;
    public bool IsVisible
    {
        get => _visible;
        set => Set(ref _visible, value);
    }
}