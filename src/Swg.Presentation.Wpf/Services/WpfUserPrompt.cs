using System.Windows;
using Swg.Application.Abstractions;

namespace Swg.Presentation.Wpf.Services;

/// <summary>用系统消息框做二次确认。默认按钮是"否"，避免手滑回车就把模组删了。</summary>
public sealed class WpfUserPrompt : IUserPrompt
{
    public bool Confirm(string title, string message)
        => MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No)
           == MessageBoxResult.Yes;
}
