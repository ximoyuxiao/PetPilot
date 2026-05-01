using System.Linq;
using PetPilot.Application.Processes;
using PetPilot.Domain.Monitoring;

namespace PetPilot.App.Dialogue;

public sealed class PetDialogueService
{
    private readonly Random _random = new();
    private string _lastLine = string.Empty;

    public PetPersona CurrentPersona { get; private set; } = PetPersona.Healing;

    public void SetPersona(PetPersona persona)
    {
        CurrentPersona = persona;
    }

    public string CreateGreetingMessage()
    {
        return Pick(CurrentPersona switch
        {
            PetPersona.Healing => new[] { "我在呢，慢慢说。", "今天也一起稳稳推进。" },
            PetPersona.Energetic => new[] { "到位！今天继续冲。", "我上线啦，随时待命。" },
            PetPersona.Professional => new[] { "已就位，请告诉我你的目标。", "工作模式在线，随时执行。" },
            _ => new[] { "嘿，我在这儿陪你。", "贴贴时间到，有事就说。" },
        });
    }

    public string CreateHelpMessage()
    {
        return "把鼠标移到我身上会出现【摸摸 / 喂食 / 打工 / 聊天 / 商店】。右键菜单是电脑工具【设置 / 系统状态 / 进程扫描】。你也可以在聊天里说：摸摸、状态值、切换到元气模式、过来。";
    }

    public string CreatePettingMessage(int mood, int energy)
    {
        return Pick(CurrentPersona switch
        {
            PetPersona.Professional => new[] { $"摸摸收到，心情 {mood}% ，体力 {energy}% 。" },
            PetPersona.Energetic => new[] { $"被摸到啦！心情 {mood}% ，体力 {energy}% 。" },
            PetPersona.Playful => new[] { $"嘿嘿，rua 得好舒服～心情 {mood}% ，体力 {energy}% 。" },
            _ => new[] { $"摸摸真治愈，我更开心了。心情 {mood}% ，体力 {energy}% 。" },
        });
    }

    public string CreateFeedMessage(int hunger, int coins)
    {
        return Pick(CurrentPersona switch
        {
            PetPersona.Professional => new[] { $"喂食完成。饱腹 {hunger}% ，金币余 {coins}。" },
            PetPersona.Energetic => new[] { $"补给成功！饱腹 {hunger}% ，金币还剩 {coins}。" },
            PetPersona.Playful => new[] { $"啊呜，真香！饱腹涨到 {hunger}% ，金币 {coins}。" },
            _ => new[] { $"谢谢投喂，我舒服多啦。饱腹 {hunger}% ，金币 {coins}。" },
        });
    }

    public string CreateFeedBlockedMessage(int coins)
    {
        return Pick(CurrentPersona switch
        {
            PetPersona.Professional => new[] { $"金币不足，当前 {coins}，无法喂食。" },
            PetPersona.Energetic => new[] { $"预算不够啦，金币只有 {coins}。" },
            PetPersona.Playful => new[] { $"小钱包空空，金币 {coins}。" },
            _ => new[] { $"我想吃饭饭，但金币只有 {coins}。" },
        });
    }

    public string CreateWorkStartedMessage(int seconds)
    {
        return Pick(CurrentPersona switch
        {
            PetPersona.Professional => new[] { $"已开始打工，预计 {seconds} 秒完成。" },
            PetPersona.Energetic => new[] { $"开工！{seconds} 秒后回来结算。" },
            PetPersona.Playful => new[] { $"我去搬砖啦，{seconds} 秒后见。" },
            _ => new[] { $"我先去打工，{seconds} 秒后回来。" },
        });
    }

    public string CreateWorkFinishedMessage(int reward, int coins)
    {
        return Pick(CurrentPersona switch
        {
            PetPersona.Professional => new[] { $"打工完成：+{reward} 金币，余额 {coins}。" },
            PetPersona.Energetic => new[] { $"收工！金币 +{reward}，现在有 {coins}。" },
            PetPersona.Playful => new[] { $"叮！到账 +{reward}，金币变成 {coins} 啦。" },
            _ => new[] { $"我回来啦，赚了 {reward} 金币，现在有 {coins}。" },
        });
    }

    public string CreateWorkBlockedMessage(string reason)
    {
        return CurrentPersona switch
        {
            PetPersona.Professional => $"当前无法打工：{reason}",
            PetPersona.Energetic => $"还不能开工：{reason}",
            PetPersona.Playful => $"打工失败啦：{reason}",
            _ => $"现在不能打工：{reason}",
        };
    }

    public string CreateNeedsReminder(int hunger, int energy)
    {
        if (hunger <= 20)
        {
            return Pick(CurrentPersona switch
            {
                PetPersona.Professional => new[] { "饱腹度偏低，建议立即喂食。" },
                PetPersona.Energetic => new[] { "肚子要见底啦，先补给一下。" },
                PetPersona.Playful => new[] { "咕噜噜，我真的饿啦。" },
                _ => new[] { "我有点饿了，能喂我一口吗？" },
            });
        }

        if (energy <= 20)
        {
            return Pick(CurrentPersona switch
            {
                PetPersona.Professional => new[] { "体力偏低，暂不建议打工。" },
                PetPersona.Energetic => new[] { "体力快没了，我先回口蓝。" },
                PetPersona.Playful => new[] { "我有点没电，想趴一会儿。" },
                _ => new[] { "我有点累，缓一下会更好。" },
            });
        }

        return string.Empty;
    }

    public string CreateSmallTalkReply(string userInput, SystemSnapshot? snapshot)
    {
        var text = userInput.Trim();
        if (string.IsNullOrWhiteSpace(text))
        {
            return Pick(CurrentPersona switch
            {
                PetPersona.Professional => new[] { "我在，给我一个目标就好。" },
                PetPersona.Energetic => new[] { "来吧，我们继续。" },
                PetPersona.Playful => new[] { "我听着呢。" },
                _ => new[] { "嗯嗯，我在。" },
            });
        }

        if (ContainsAny(text, "你好", "哈喽", "hi", "hello", "在吗"))
        {
            return CreateGreetingMessage();
        }

        if (ContainsAny(text, "你是谁", "你叫什么", "你是干嘛", "你是做什么"))
        {
            return "我是你的桌面宠物助手 PetPilot，会陪你聊天，也会帮你盯电脑状态。";
        }

        if (ContainsAny(text, "为什么叫这个名字", "名字怎么来的", "为什么叫你", "为什么叫这个名", "为什么叫派派", "为什么叫你派派"))
        {
            return Pick(CurrentPersona switch
            {
                PetPersona.Professional => new[] { "这个名字简短、好记，也更符合我作为桌面陪伴助手的定位。" },
                PetPersona.Energetic => new[] { "这个名字读起来顺口又有活力，和我这个桌面小搭子很搭！" },
                PetPersona.Playful => new[] { "这个名字听起来软乎乎的，像会一直陪在你桌面旁边的小伙伴。" },
                _ => new[] { "这个名字听起来温柔又亲近，像会一直陪在你身边的小伙伴。" },
            });
        }

        if (ContainsAny(text, "你会什么", "功能", "能做什么", "帮助", "help"))
        {
            return CreateHelpMessage();
        }

        if (ContainsAny(text, "谢谢", "感谢", "辛苦"))
        {
            return Pick(CurrentPersona switch
            {
                PetPersona.Professional => new[] { "收到，我会继续稳定支持。" },
                PetPersona.Energetic => new[] { "不辛苦，我们继续冲。" },
                PetPersona.Playful => new[] { "嘿嘿，被夸了，我更卖力啦。" },
                _ => new[] { "不客气，我会一直陪着你。" },
            });
        }

        if (ContainsAny(text, "累", "烦", "崩溃", "压力", "焦虑", "难受"))
        {
            return Pick(CurrentPersona switch
            {
                PetPersona.Professional => new[] { "先休息 5 分钟，再回来，我们按优先级解决。" },
                PetPersona.Energetic => new[] { "先深呼吸，我和你一起把任务拆小。" },
                PetPersona.Playful => new[] { "先喝口水，我在这儿陪你缓一缓。" },
                _ => new[] { "辛苦了，你已经很棒了，我在你旁边。" },
            });
        }

        if (ContainsAny(text, "可爱", "喜欢你", "真棒", "厉害", "爱你"))
        {
            return Pick(CurrentPersona switch
            {
                PetPersona.Professional => new[] { "感谢认可，我会持续优化体验。" },
                PetPersona.Energetic => new[] { "好耶，动力拉满。" },
                PetPersona.Playful => new[] { "再夸一句，我就开始摇尾巴。" },
                _ => new[] { "听到这句我心情+100。" },
            });
        }

        if (snapshot is not null)
        {
            return $"现在是{ToChineseLevel(snapshot.AlertLevel)}状态，CPU {snapshot.CpuUsagePercent:0}% / 内存 {snapshot.MemoryUsagePercent:0}%。";
        }

        if (text.EndsWith("?") || text.EndsWith("？"))
        {
            return Pick(CurrentPersona switch
            {
                PetPersona.Professional => new[] { "这个问题我能继续帮你细化，你更想先看哪一部分？" },
                PetPersona.Energetic => new[] { "可以！你想先从最急的那步开始吗？" },
                PetPersona.Playful => new[] { "我可以帮你一起想，我们先挑最简单的一步？" },
                _ => new[] { "我在听，咱们可以一步一步来。" },
            });
        }

        return Pick(CurrentPersona switch
        {
            PetPersona.Professional => new[] { "收到，我会继续跟进。", "明白了，我在这里支持你。" },
            PetPersona.Energetic => new[] { "好，继续推进！", "收到，我们稳步往前。" },
            PetPersona.Playful => new[] { "好哒，我陪你一起。", "OK，我一直在线。" },
            _ => new[] { "嗯嗯，我在旁边陪着你。", "好的，有需要就戳我。" },
        });
    }

    public string CreateAiDriftFallbackMessage(string userInput, SystemSnapshot? snapshot)
    {
        if (ContainsAny(userInput, "在干嘛", "干嘛呢", "在吗", "聊聊", "无聊", "抱抱", "摸摸", "贴贴"))
        {
            return Pick(CurrentPersona switch
            {
                PetPersona.Professional => new[] { "我在后台帮你盯状态，也在等你下一条指令。" },
                PetPersona.Energetic => new[] { "我在呀！一边看系统，一边陪你聊天。" },
                PetPersona.Playful => new[] { "我在你旁边晃悠呢，随时等你戳我。" },
                _ => new[] { "我在呢，正乖乖陪着你，也在帮你盯电脑状态。" },
            });
        }

        if (snapshot is not null)
        {
            return $"我先不长篇讲解啦。现在电脑是{ToChineseLevel(snapshot.AlertLevel)}状态，CPU {snapshot.CpuUsagePercent:0}% / 内存 {snapshot.MemoryUsagePercent:0}%。";
        }

        return Pick(CurrentPersona switch
        {
            PetPersona.Professional => new[] { "我先给你短答版本。你可以直接说“看CPU”或“刷新进程”。" },
            PetPersona.Energetic => new[] { "收到，我改成短回复模式。你下一句我马上接。" },
            PetPersona.Playful => new[] { "刚刚我说跑偏啦，重新来。我会用更像宠物的方式和你聊。" },
            _ => new[] { "抱歉刚刚没接好，我会更像宠物一点，短短地陪你聊。" },
        });
    }

    public string CreatePersonaSwitchedMessage(PetPersona persona)
    {
        return Pick(persona switch
        {
            PetPersona.Healing => new[] { "切到治愈模式，慢慢来也没关系。" },
            PetPersona.Energetic => new[] { "元气模式开启，出发！" },
            PetPersona.Professional => new[] { "专业模式已启用。" },
            _ => new[] { "俏皮模式上线，今天要可爱一点。" },
        });
    }

    public string CreateTapMessage(MonitorAlertLevel level, double cpuUsagePercent, double memoryUsagePercent)
    {
        return level switch
        {
            MonitorAlertLevel.Critical => Pick(new[]
            {
                $"有点红温，CPU {cpuUsagePercent:0}% / 内存 {memoryUsagePercent:0}%。",
                "我盯着高压状态呢，先把重任务缓一缓。"
            }),
            MonitorAlertLevel.Warning => Pick(new[]
            {
                "系统有点忙，我继续看着。",
                $"当前偏忙：CPU {cpuUsagePercent:0}% / 内存 {memoryUsagePercent:0}%。"
            }),
            _ => Pick(new[] { "嘿，我在。", "摸摸头，今天也很棒。", "需要我帮你做什么？" }),
        };
    }

    public string CreateStatusMessage(SystemSnapshot snapshot)
    {
        return snapshot.AlertLevel switch
        {
            MonitorAlertLevel.Critical => $"告警：CPU {snapshot.CpuUsagePercent:0}% / 内存 {snapshot.MemoryUsagePercent:0}% 。",
            MonitorAlertLevel.Warning => $"注意：CPU {snapshot.CpuUsagePercent:0}% / 内存 {snapshot.MemoryUsagePercent:0}% 。",
            _ => Pick(new[] { "系统状态稳定。", "运行平稳，一切正常。", "后台很安静。" }),
        };
    }

    public string CreateRecoveredMessage(SystemSnapshot snapshot)
    {
        return Pick(new[] { "负载回落了，已经恢复稳定。", "刚才那波压力过去了。", "状态恢复正常。" });
    }

    public string CreateThresholdSavedMessage()
    {
        return Pick(new[] { "阈值已保存并生效。", "新的提醒阈值已经启用。", "配置更新完成。" });
    }

    public string CreateProcessActionMessage(ProcessActionResult result)
    {
        return result.IsSuccess
            ? $"执行成功：{result.Message}"
            : $"执行失败：{result.Message}";
    }

    public string CreateSecurityAlertMessage(IReadOnlyList<SuspiciousProcessFinding> findings)
    {
        if (findings.Count == 0)
        {
            return "目前没有发现异常进程。";
        }

        var top = findings
            .Take(2)
            .Select(x => $"{x.ProcessName}({x.ProcessId})")
            .ToArray();

        var hasHighRisk = findings.Any(x => x.Severity == SuspiciousProcessSeverity.High);
        var headline = hasHighRisk ? "我发现了高风险进程" : "我发现了可疑进程";
        var detail = findings[0].Reason;

        return $"{headline}：{string.Join("，", top)}。可疑行为：{detail}。{findings[0].Suggestion}";
    }

    public string CreateMonitorErrorMessage()
    {
        return Pick(new[] { "监控有点抖动，我在自动恢复。", "采样出现小问题，正在重试。" });
    }

    private string Pick(string[] candidates)
    {
        if (candidates.Length == 0)
        {
            return string.Empty;
        }

        if (candidates.Length == 1)
        {
            _lastLine = candidates[0];
            return candidates[0];
        }

        for (var i = 0; i < 6; i++)
        {
            var line = candidates[_random.Next(candidates.Length)];
            if (!string.Equals(line, _lastLine, StringComparison.Ordinal))
            {
                _lastLine = line;
                return line;
            }
        }

        var fallback = candidates[_random.Next(candidates.Length)];
        _lastLine = fallback;
        return fallback;
    }

    private static bool ContainsAny(string text, params string[] keywords)
    {
        foreach (var keyword in keywords)
        {
            if (text.Contains(keyword, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static string ToChineseLevel(MonitorAlertLevel level)
    {
        return level switch
        {
            MonitorAlertLevel.Critical => "告警",
            MonitorAlertLevel.Warning => "注意",
            _ => "正常",
        };
    }
}

