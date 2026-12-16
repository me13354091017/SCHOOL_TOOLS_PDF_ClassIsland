using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ClassIsland.Core;
using ClassIsland.Core.Abstractions;
using ClassIsland.Core.Abstractions.Automation;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Core.Attributes;
using ClassIsland.Core.Extensions.Registry;
using ClassIsland.Shared.Enums;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace SchoolTools.StpClassIslandPlugin;

[PluginEntrance]
public class Plugin : PluginBase
{
    /// <summary>本插件只支持并适配 ClassIsland 2.1.0.1。</summary>
    public const string SupportedClassIslandVersion = "2.1.0.1";

    public override void Initialize(HostBuilderContext context, IServiceCollection services)
    {
        if (!string.Equals(AppBase.AppVersion, SupportedClassIslandVersion, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                $"SCHOOL_TOOLS PDF 联动插件仅支持 ClassIsland {SupportedClassIslandVersion}（当前版本：{AppBase.AppVersion}）。");
        }

        // 自动化行动：把 STP 常用操作暴露到 ClassIsland 的「自动化 → 行动」菜单
        services.AddAction<OpenBoardAction>();
        services.AddAction<CloseBoardAction>();
        services.AddAction<SavePdfAction>();
        services.AddAction<SaveAndCloseAction>();
        services.AddAction<HomeAction>();
        services.AddAction<ToolPenAction>();
        services.AddAction<ToolEraserAction>();
        services.AddAction<ToolSelectAction>();
        services.AddAction<ToolLaserAction>();
        services.AddAction<BoardPrevAction>();
        services.AddAction<BoardNextAction>();
        services.AddAction<BoardAddAction>();
        services.AddAction<BoardPreviewAction>();
        services.AddAction<ClearBoardPageAction>();
        services.AddAction<UndoAction>();
        services.AddAction<RedoAction>();
        services.AddAction<ToggleSettingsAction>();
        services.AddAction<ExitAppAction>();

        // 后台服务：持续把 ClassIsland 的当前时间/课表/下课信号推送给 STP
        services.AddSingleton<StpScheduleReporter>();
        services.AddSingleton<IHostedService>(sp => sp.GetRequiredService<StpScheduleReporter>());
    }
}

internal static class StpBridge
{
    public const string BaseUrl = "http://127.0.0.1:17890";
    private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromMilliseconds(700) };

    public static async Task<bool> PostAsync(string path, string jsonBody)
    {
        try
        {
            using var content = new StringContent(jsonBody ?? "{}", Encoding.UTF8, "application/json");
            using var resp = await Http.PostAsync(BaseUrl + path, content).ConfigureAwait(false);
            return resp.IsSuccessStatusCode;
        }
        catch
        {
            return false;
        }
    }

    public static Task<bool> SendCommandAsync(string action)
        => PostAsync("/command", "{\"action\":\"" + Escape(action) + "\"}");

    public static string Escape(string s)
    {
        if (string.IsNullOrEmpty(s)) return "";
        var sb = new StringBuilder(s.Length + 8);
        foreach (char c in s)
        {
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '"': sb.Append("\\\""); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': sb.Append("\\r"); break;
                case '\t': sb.Append("\\t"); break;
                default:
                    if (c < 0x20) sb.Append("\\u").Append(((int)c).ToString("x4"));
                    else sb.Append(c);
                    break;
            }
        }
        return sb.ToString();
    }
}

public abstract class StpActionBase : ActionBase
{
    protected abstract string Command { get; }

    protected override async Task OnInvoke()
    {
        await base.OnInvoke();
        await StpBridge.SendCommandAsync(Command);
    }
}

[ActionInfo("schooltools.stp.open-board", "STP：打开黑板", null, true, "SCHOOL_TOOLS PDF")]
public class OpenBoardAction : StpActionBase { protected override string Command => "open-board"; }

[ActionInfo("schooltools.stp.close-board", "STP：关闭黑板", null, true, "SCHOOL_TOOLS PDF")]
public class CloseBoardAction : StpActionBase { protected override string Command => "close-board"; }

[ActionInfo("schooltools.stp.save-pdf", "STP：保存墨迹到原 PDF", null, true, "SCHOOL_TOOLS PDF")]
public class SavePdfAction : StpActionBase { protected override string Command => "save"; }

[ActionInfo("schooltools.stp.save-close", "STP：保存到原 PDF 并关闭", null, true, "SCHOOL_TOOLS PDF")]
public class SaveAndCloseAction : StpActionBase { protected override string Command => "save-close"; }

[ActionInfo("schooltools.stp.home", "STP：关闭文档回到主页", null, true, "SCHOOL_TOOLS PDF")]
public class HomeAction : StpActionBase { protected override string Command => "home"; }

[ActionInfo("schooltools.stp.tool-pen", "STP：切换画笔", null, true, "SCHOOL_TOOLS PDF")]
public class ToolPenAction : StpActionBase { protected override string Command => "tool:pen"; }

[ActionInfo("schooltools.stp.tool-eraser", "STP：切换橡皮", null, true, "SCHOOL_TOOLS PDF")]
public class ToolEraserAction : StpActionBase { protected override string Command => "tool:eraser"; }

[ActionInfo("schooltools.stp.tool-select", "STP：切换选择工具", null, true, "SCHOOL_TOOLS PDF")]
public class ToolSelectAction : StpActionBase { protected override string Command => "tool:select"; }

[ActionInfo("schooltools.stp.tool-laser", "STP：切换激光笔", null, true, "SCHOOL_TOOLS PDF")]
public class ToolLaserAction : StpActionBase { protected override string Command => "tool:laser"; }

[ActionInfo("schooltools.stp.board-prev", "STP：黑板上一页", null, true, "SCHOOL_TOOLS PDF")]
public class BoardPrevAction : StpActionBase { protected override string Command => "board-prev"; }

[ActionInfo("schooltools.stp.board-next", "STP：黑板下一页", null, true, "SCHOOL_TOOLS PDF")]
public class BoardNextAction : StpActionBase { protected override string Command => "board-next"; }

[ActionInfo("schooltools.stp.board-add", "STP：黑板加一页", null, true, "SCHOOL_TOOLS PDF")]
public class BoardAddAction : StpActionBase { protected override string Command => "board-add"; }

[ActionInfo("schooltools.stp.board-preview", "STP：打开黑板页预览", null, true, "SCHOOL_TOOLS PDF")]
public class BoardPreviewAction : StpActionBase { protected override string Command => "board-preview"; }

[ActionInfo("schooltools.stp.clear-board-page", "STP：清空当前黑板页", null, true, "SCHOOL_TOOLS PDF")]
public class ClearBoardPageAction : StpActionBase { protected override string Command => "clear-board-page"; }

[ActionInfo("schooltools.stp.undo", "STP：撤销", null, true, "SCHOOL_TOOLS PDF")]
public class UndoAction : StpActionBase { protected override string Command => "undo"; }

[ActionInfo("schooltools.stp.redo", "STP：重做", null, true, "SCHOOL_TOOLS PDF")]
public class RedoAction : StpActionBase { protected override string Command => "redo"; }

[ActionInfo("schooltools.stp.toggle-settings", "STP：打开/关闭设置", null, true, "SCHOOL_TOOLS PDF")]
public class ToggleSettingsAction : StpActionBase { protected override string Command => "toggle-settings"; }

[ActionInfo("schooltools.stp.exit", "STP：退出应用", null, true, "SCHOOL_TOOLS PDF")]
public class ExitAppAction : StpActionBase { protected override string Command => "exit"; }
