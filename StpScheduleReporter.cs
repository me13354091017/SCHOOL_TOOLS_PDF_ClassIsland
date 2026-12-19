using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using ClassIsland.Core.Abstractions.Services;
using ClassIsland.Shared.Enums;
using ClassIsland.Shared.Models.Profile;
using Microsoft.Extensions.Hosting;

namespace SchoolTools.StpClassIslandPlugin;

/// <summary>后台服务：每秒把 ClassIsland 的当前时间状态、科目、今日课表与剩余时间推送到 STP；
/// 下课时额外推送 /event/class-end 触发 STP 自动保存到原 PDF 并关闭。</summary>
public sealed class StpScheduleReporter : IHostedService
{
    private readonly ILessonsService _lessons;
    private readonly IExactTimeService _time;
    private readonly IProfileService _profile;
    private CancellationTokenSource _cts;
    private Task _loop;
    private TimeState _lastState = TimeState.None;

    public StpScheduleReporter(ILessonsService lessons, IExactTimeService time, IProfileService profile)
    {
        _lessons = lessons;
        _time = time;
        _profile = profile;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _cts = new CancellationTokenSource();
        _lessons.OnBreakingTime += Lessons_OnBreakingTime;
        _lessons.OnAfterSchool += Lessons_OnAfterSchool;
        _loop = Task.Run(() => LoopAsync(_cts.Token));
        return Task.CompletedTask;
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        try { _lessons.OnBreakingTime -= Lessons_OnBreakingTime; } catch { }
        try { _lessons.OnAfterSchool -= Lessons_OnAfterSchool; } catch { }
        try { _cts?.Cancel(); } catch { }
        if (_loop != null)
        {
            try { await Task.WhenAny(_loop, Task.Delay(1500, cancellationToken)).ConfigureAwait(false); } catch { }
        }
    }

    private void Lessons_OnBreakingTime(object sender, EventArgs e) => TriggerClassEnd();
    private void Lessons_OnAfterSchool(object sender, EventArgs e) => TriggerClassEnd();

    private DateTime _lastEndSentUtc = DateTime.MinValue;
    private void TriggerClassEnd()
    {
        var now = DateTime.UtcNow;
        if ((now - _lastEndSentUtc).TotalSeconds < 2) return;
        _lastEndSentUtc = now;
        _ = SendClassEndWithRetryAsync();
    }

    /// <summary>下课事件发送带重试：STP 保存/重开 PDF 或短时忙碌时单次 700ms 超时可能失败，
    /// 重试几次确保自动保存与关闭不会因一次请求失败而丢失。</summary>
    private static async Task SendClassEndWithRetryAsync()
    {
        int[] delaysMs = { 0, 500, 1200 };
        foreach (int delay in delaysMs)
        {
            if (delay > 0)
            {
                try { await Task.Delay(delay).ConfigureAwait(false); } catch { return; }
            }
            if (await StpBridge.PostAsync("/event/class-end", "{}").ConfigureAwait(false))
                return;
        }
    }

    private async Task LoopAsync(CancellationToken token)
    {
        int tick = 0;
        while (!token.IsCancellationRequested)
        {
            try
            {
                var state = _lessons.CurrentState;
                // 只要离开 OnClass（课间/放学/进入预备等）就视为下课，避免只认 Breaking/AfterSchool 时漏触发自动保存
                if (_lastState == TimeState.OnClass && state != TimeState.OnClass)
                    TriggerClassEnd();
                _lastState = state;

                // 状态变化即时推送；平时每 1 秒同步一次。
                await StpBridge.PostAsync("/schedule", BuildPayload());
            }
            catch
            {
                // ClassIsland 关闭/服务未就绪等不抛出
            }
            try { await Task.Delay(1000, token).ConfigureAwait(false); } catch { break; }
            tick++;
        }
    }

    private string BuildPayload()
    {
        var lessons = _lessons;
        ClassPlan plan = null;
        try { plan = lessons.CurrentClassPlan; } catch { }
        TryGetSubjectName(lessons.CurrentSubject, out var currentSubjectName);

        string nextSubject = "";
        try { nextSubject = lessons.NextClassSubject?.Name ?? ""; } catch { }
        string nextStart = "";
        try { nextStart = FormatTime(lessons.NextClassTimeLayoutItem.StartTime); } catch { }

        var classes = new List<string>();
        try
        {
            if (plan != null)
            {
                var infos = plan.Classes
                    .OrderBy(c => SafeStart(c.CurrentTimeLayoutItem))
                    .ToList();
                foreach (var info in infos)
                {
                    var item = info.CurrentTimeLayoutItem;
                    string subject = "";
                    try
                    {
                        if (_profile?.Profile?.Subjects != null && _profile.Profile.Subjects.TryGetValue(info.SubjectId, out var s))
                            subject = s?.Name ?? "";
                    }
                    catch { }
                    if (string.IsNullOrEmpty(subject)) continue;
                    classes.Add("{\"start\":\"" + FormatTime(item.StartTime) + "\",\"end\":\"" + FormatTime(item.EndTime)
                        + "\",\"subject\":\"" + StpBridge.Escape(subject) + "\",\"type\":0}");
                }
            }
        }
        catch { }

        TimeState st = lessons.CurrentState;
        string state = st.ToString();
        string stateLabel = st == TimeState.OnClass ? "上课" : st == TimeState.Breaking ? "课间休息" : st == TimeState.AfterSchool ? "放学" : "空闲";
        string subjectName = currentSubjectName ?? "";
        string start = "";
        string end = "";
        try
        {
            start = FormatTime(lessons.CurrentTimeLayoutItem.StartTime);
            end = FormatTime(lessons.CurrentTimeLayoutItem.EndTime);
        }
        catch { }
        int remaining = 0;
        if (st == TimeState.OnClass)
        {
            try { remaining = Math.Max(0, (int)lessons.OnBreakingTimeLeftTime.TotalSeconds); } catch { }
        }
        string planName = "";
        try { planName = plan?.Name ?? ""; } catch { }

        var sb = new StringBuilder();
        sb.Append("{");
        sb.Append("\"state\":\"").Append(StpBridge.Escape(state)).Append("\",");
        sb.Append("\"stateLabel\":\"").Append(StpBridge.Escape(stateLabel)).Append("\",");
        sb.Append("\"subject\":\"").Append(StpBridge.Escape(subjectName)).Append("\",");
        sb.Append("\"start\":\"").Append(FormatTimeText(start)).Append("\",");
        sb.Append("\"end\":\"").Append(FormatTimeText(end)).Append("\",");
        sb.Append("\"remainingSeconds\":").Append(remaining).Append(",");
        sb.Append("\"planName\":\"").Append(StpBridge.Escape(planName)).Append("\",");
        sb.Append("\"nextSubject\":\"").Append(StpBridge.Escape(nextSubject)).Append("\",");
        sb.Append("\"nextStart\":\"").Append(FormatTimeText(nextStart)).Append("\",");
        sb.Append("\"layout\":[").Append(string.Join(",", classes.ToArray())).Append("]");
        sb.Append("}");
        return sb.ToString();
    }

    private static TimeSpan SafeStart(TimeLayoutItem item)
    {
        try { return item.StartTime; } catch { return TimeSpan.Zero; }
    }

    private static string FormatTime(TimeSpan ts)
        => $"{(int)ts.TotalHours:00}:{ts.Minutes:00}";

    private static string FormatTimeText(string s)
        => s.Length == 5 ? s : (string.IsNullOrEmpty(s) ? "00:00" : s);

    private static void TryGetSubjectName(Subject subject, out string name)
    {
        name = "";
        try { name = subject?.Name ?? ""; } catch { }
    }
}
