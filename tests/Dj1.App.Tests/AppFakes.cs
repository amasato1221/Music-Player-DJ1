using Dj1.ViewModels.P1;
using Dj1.App.Hosting;
using Dj1.ViewModels;
using MusicSoftware.Core.Diagnostics;
using MusicSoftware.Core.Update;

namespace Dj1.App.Tests;

/// <summary>偽の更新の仕組み（呼ばれた内容を覚える）。</summary>
public sealed class FakeUpdateClient : IUpdateClient
{
    /// <summary>インストール版か</summary>
    public bool IsInstalled { get; set; } = true;

    /// <inheritdoc />
    public string? CurrentVersion { get; set; } = "0.1.0";

    /// <summary>確認の結果（null は最新版）</summary>
    public UpdateCheckResult? Result { get; set; }

    /// <summary>確認のたびに読んだ系統</summary>
    public List<UpdateChannel> CheckedChannels { get; } = [];

    /// <summary>系統を読む処理（AppHost から渡される）</summary>
    public Func<UpdateChannel>? Channel { get; set; }

    /// <summary>ApplyOnExit の引数</summary>
    public List<bool> AppliedOnExit { get; } = [];

    /// <inheritdoc />
    public Task<UpdateCheckResult?> CheckForUpdateAsync(CancellationToken cancellationToken)
    {
        CheckedChannels.Add(Channel!());
        return Task.FromResult(Result);
    }

    /// <inheritdoc />
    public Task DownloadAsync(Action<int> progress, CancellationToken cancellationToken)
    {
        progress(100);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public void ApplyAndRestart() => throw new NotSupportedException("アプリからは使わない");

    /// <inheritdoc />
    public void ApplyOnExit(bool restart) => AppliedOnExit.Add(restart);
}

/// <summary>偽の小さな画面（答えを決めておき、出た画面を覚える）。</summary>
public sealed class FakeDialogs : IAppDialogs
{
    /// <summary>設定画面の答え</summary>
    public Func<SettingsViewModel, Task<bool>> Settings { get; set; } = _ => Task.FromResult(false);

    /// <summary>利用上の注意の答え</summary>
    public bool AgreeNotice { get; set; } = true;

    /// <summary>はい／いいえの答え</summary>
    public bool AskAnswer { get; set; } = true;

    /// <summary>ヘルプが出たときの処理</summary>
    public Func<HelpViewModel, Task> Help { get; set; } = _ => Task.CompletedTask;

    /// <summary>出た画面の記録（"settings" "notice" "ask:題名" "inform:題名" "help"）</summary>
    public List<string> Shown { get; } = [];

    /// <summary>お知らせの本文</summary>
    public List<string> Messages { get; } = [];

    /// <inheritdoc />
    public Task<bool> ShowSettingsAsync(SettingsViewModel viewModel)
    {
        Shown.Add("settings");
        return Settings(viewModel);
    }

    /// <inheritdoc />
    public Task<bool> ShowUsageNoticeAsync(UsageNoticeViewModel viewModel)
    {
        Shown.Add("notice");
        return Task.FromResult(AgreeNotice);
    }

    /// <inheritdoc />
    public Task<bool> AskAsync(string title, string message)
    {
        Shown.Add("ask:" + title);
        Messages.Add(message);
        return Task.FromResult(AskAnswer);
    }

    /// <inheritdoc />
    public Task InformAsync(string title, string message)
    {
        Shown.Add("inform:" + title);
        Messages.Add(message);
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public Task ShowHelpAsync(HelpViewModel viewModel)
    {
        Shown.Add("help");
        return Help(viewModel);
    }

    /// <summary>「P1 から取り込み」の窓が出たときの処理</summary>
    public Func<P1ImportViewModel, Task> P1Import { get; set; } = _ => Task.CompletedTask;

    /// <summary>パート分離の準備の窓の答え</summary>
    public Func<StemModelViewModel, Task<bool>> StemModel { get; set; } = _ => Task.FromResult(false);

    /// <inheritdoc />
    public Task ShowP1ImportAsync(P1ImportViewModel viewModel)
    {
        Shown.Add("p1import");
        return P1Import(viewModel);
    }

    /// <inheritdoc />
    public Task<bool> ShowStemModelAsync(StemModelViewModel viewModel)
    {
        Shown.Add("stemmodel");
        return StemModel(viewModel);
    }

    /// <summary>録音の保存の窓が出たときの処理</summary>
    public Func<Dj1.ViewModels.Recording.RecordingSaveViewModel, Task> RecordingSave { get; set; } = _ => Task.CompletedTask;

    /// <inheritdoc />
    public Task ShowRecordingSaveAsync(Dj1.ViewModels.Recording.RecordingSaveViewModel viewModel)
    {
        Shown.Add("recordingsave");
        return RecordingSave(viewModel);
    }

    /// <summary>キー割り当ての窓の受け答え（既定はキャンセル）</summary>
    public Func<MusicSoftware.Core.ViewModels.ShortcutSettingsViewModel, Task<bool>> KeyBindings { get; set; } = _ => Task.FromResult(false);

    /// <inheritdoc />
    public Task<bool> ShowKeyBindingsAsync(MusicSoftware.Core.ViewModels.ShortcutSettingsViewModel viewModel)
    {
        Shown.Add("keybindings");
        return KeyBindings(viewModel);
    }
}

/// <summary>送った報告を覚える窓口。</summary>
public sealed class ListProblemReporter : IProblemReporter
{
    /// <summary>送った報告</summary>
    public List<ProblemReport> Reports { get; } = [];

    /// <inheritdoc />
    public void Report(ProblemReport report) => Reports.Add(report);
}
