using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;
using AvatarExplorer.UI.Interfaces;
using AvatarExplorer.UI.Services.System;

namespace AvatarExplorer.UI.Views;

/// <summary>
/// Esc キーで閉じる処理を共通化する View の基底クラスです。
/// DataContext が <see cref="IClosableViewModel"/> を実装している場合、Esc キー押下時に <see cref="IClosableViewModel.OnCloseRequested"/> を呼び出します。
/// </summary>
public abstract class ClosableViewBase : OverlayViewBase
{
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        TopLevelProvider.Current?.AddHandler(KeyDownEvent, OnKeyDown);
        base.OnAttachedToVisualTree(e);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        TopLevelProvider.Current?.RemoveHandler(KeyDownEvent, OnKeyDown);
        base.OnDetachedFromVisualTree(e);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.Key != Key.Escape) return;
        if (!IsTop()) return;
        if (DataContext is not IClosableViewModel closableViewModel) return;

        OnEscapeKeyPressed(closableViewModel);
        e.Handled = true;
    }

    /// <summary>
    /// Esc キー押下時に ViewModel を閉じる処理を行います。
    /// </summary>
    protected virtual void OnEscapeKeyPressed(IClosableViewModel viewModel)
    {
        viewModel.OnCloseRequested();
    }

    private bool IsTop()
    {
        // 表示されてなければ対象ではない
        if (!IsEffectivelyVisible) return false;

        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null) return false;

        // MainWindow.axaml の子要素の順序がそのまま重なり順になるため、
        // 可視のオーバーレイのうち最後にあるものを最前面とみなす。
        var topmost = topLevel.GetVisualDescendants()
            .OfType<OverlayViewBase>()
            .LastOrDefault(view => view.IsEffectivelyVisible);

        return ReferenceEquals(topmost, this);
    }
}

