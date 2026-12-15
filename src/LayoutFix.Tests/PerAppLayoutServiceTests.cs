using LayoutFix.Infrastructure.Services;

namespace LayoutFix.Tests;

public sealed class PerAppLayoutServiceTests
{
    [Fact]
    public void OnPoll_RestoresRememberedLayoutOnProcessSwitchWhenEnabled()
    {
        var service = new PerAppLayoutService();
        var switchedTo = new List<string>();

        Assert.False(service.OnPoll("notepad.exe", "ru-RU", rememberLayoutEnabled: true, code =>
        {
            switchedTo.Add(code);
            return true;
        }));
        Assert.Equal("ru-RU", service.GetRememberedLayout("notepad"));

        Assert.False(service.OnPoll("chrome.exe", "en-US", rememberLayoutEnabled: true, code =>
        {
            switchedTo.Add(code);
            return true;
        }));
        Assert.Empty(switchedTo);

        Assert.True(service.OnPoll("notepad.exe", "en-US", rememberLayoutEnabled: true, code =>
        {
            switchedTo.Add(code);
            return true;
        }));
        Assert.Equal(["ru-RU"], switchedTo);
    }

    [Fact]
    public void OnPoll_DoesNotRestoreWhenFeatureDisabledOrForSystemProcesses()
    {
        var service = new PerAppLayoutService();
        var switched = false;

        service.OnPoll("notepad.exe", "ru-RU", rememberLayoutEnabled: false, _ => { switched = true; return true; });
        service.OnPoll("chrome.exe", "en-US", rememberLayoutEnabled: false, _ => { switched = true; return true; });
        service.OnPoll("notepad.exe", "en-US", rememberLayoutEnabled: false, _ => { switched = true; return true; });
        service.OnPoll("LayoutFix.exe", "uk-UA", rememberLayoutEnabled: true, _ => { switched = true; return true; });

        Assert.False(switched);
        Assert.Null(service.GetRememberedLayout("LayoutFix.exe"));
    }
}
