using System;
using System.IO;
using System.Net.Http;
using System.Threading;
using System.Windows;

namespace Lumio;

internal partial class PanelWindow
{
    private CancellationTokenSource? _updateTask;
    private UpdatePackage? _available;
    private bool _installed, _cancelRequested;

    private void OpenUpdates(object sender, RoutedEventArgs e)
    {
        ShowDialogPanel(UpdatePanel, "软件更新");
        if (_updateTask == null && _available == null) UpdateActionClick(sender, e);
    }

    private void SetUpdateState(string title, string hint, string action)
    {
        UpdateTitle.Text = title;
        UpdateHint.Text = hint;
        UpdateAction.Content = action;
        UpdateProgress.Visibility = Visibility.Collapsed;
        CheckUpdate.Content = _updateTask != null ? "查看进度" : _available != null ? "发现新版" : "检查更新";
    }

    private async void UpdateActionClick(object sender, RoutedEventArgs e)
    {
        if (_updateTask != null) { _cancelRequested = true; _updateTask.Cancel(); return; }
        var package = _available;
        bool downloading = package != null;
        using var operation = new CancellationTokenSource(TimeSpan.FromSeconds(downloading ? 600 : 20));
        _updateTask = operation;
        try
        {
            var token = operation.Token;
            if (package == null)
            {
                _installed = !_simulate && Updates.Installed();
                UpdateVersion.Text = $"v{Updates.Current}  ·  {Updates.Edition} {(_installed ? "安装版" : "便携版")}";
                SetUpdateState("正在检查更新", "正在连接 GitHub，获取最新正式版。", "取消检查");
                if (!_simulate && !Updates.CanUpdate)
                {
                    SetUpdateState("无法原地更新", "请使用正式版安装包，或将便携版程序命名为 Lumio.exe 后重试。", "重新检查");
                    return;
                }
                _available = _simulate ? null : await Updates.CheckAsync(token);
                token.ThrowIfCancellationRequested();
                if (_available == null) SetUpdateState("已是最新版本", "当前版本无需更新。", "重新检查");
                else ShowAvailableUpdate(_available);
                return;
            }
            if (_simulate) return;
            SetUpdateState($"正在下载 v{package.Version}", "下载完成后将校验文件并重启 Lumio。", "取消下载");
            UpdateProgress.Value = 0;
            UpdateProgress.Visibility = Visibility.Visible;
            var progress = new Progress<int>(percent =>
            {
                if (_updateTask != operation) return;
                UpdateProgress.Value = percent;
                UpdateTitle.Text = percent == 100 ? "正在校验更新包" : $"正在下载  {percent}%";
            });
            await Updates.DownloadAndRunAsync(package, _installed, progress, token);
            IsExiting = true;
            Application.Current.Shutdown();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            _available = null;
            string reason = ex switch
            {
                OperationCanceledException when _cancelRequested => "操作已取消，当前版本没有变化。",
                OperationCanceledException or HttpRequestException => "无法连接 GitHub 或请求超时，请检查网络后重试。",
                InvalidDataException => "更新包信息或校验值不匹配，已停止更新。",
                UnauthorizedAccessException or IOException => "无法保存更新包，请检查磁盘空间和目录权限。",
                _ => "未能完成更新，请稍后重试或从 GitHub 下载。"
            };
            SetUpdateState(_cancelRequested ? "已取消" : downloading ? "更新失败" : "检查失败", reason, "重新检查");
        }
        finally
        {
            _updateTask = null;
            _cancelRequested = false;
            CheckUpdate.Content = _available != null ? "发现新版" : "检查更新";
        }
    }

    internal void ShowAvailableUpdate(UpdatePackage package)
    {
        SetUpdateState($"发现新版 v{package.Version}",
            $"下载 {package.Size / 1000000d:0.##} MB，校验后将重启 Lumio。\n保留场景和设置。" + (_vm.Awake ? "本次常亮将结束。" : ""), "更新并重启");
    }
}
