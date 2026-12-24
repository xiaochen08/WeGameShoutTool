using System;

namespace WeGameShoutTool
{
    internal sealed class StatusBadgePresentation
    {
        public string Text;
        public SemanticTone Tone;
        public string Tooltip;

        public StatusBadgePresentation(string text, SemanticTone tone, string tooltip = null)
        {
            Text = text ?? string.Empty;
            Tone = tone;
            Tooltip = tooltip;
        }
    }

    internal sealed class WorkflowPresentation
    {
        public string Message;
        public SemanticTone Tone;
        public bool ReadyToApply;
        public string ApplyTooltip;
    }

    internal static class ShoutViewModel
    {
        public static WorkflowPresentation BuildWorkflow(
            bool runningAsAdministrator,
            int compatibilityCode,
            WeGameStatus weGameStatus,
            bool hasSeenWeGameRunning,
            bool hasCurrentJson,
            bool hasConfirmedContent,
            bool patchBusy,
            bool patchApplied)
        {
            WeGameStatus status = weGameStatus ?? new WeGameStatus();
            bool isCompatible = compatibilityCode == 1 || compatibilityCode == 2;
            bool installVerified = isCompatible && !string.IsNullOrWhiteSpace(status.ExecutablePath);
            string instruction = WorkflowGuide.GetInstruction(
                status.IsRunning,
                hasSeenWeGameRunning,
                hasCurrentJson,
                hasConfirmedContent,
                patchBusy,
                patchApplied,
                installVerified);

            string message;
            if (!runningAsAdministrator)
            {
                message = "需要管理员权限：请点击右上角“以管理员身份重新打开”，授权后再安装强力覆盖。";
            }
            else if (compatibilityCode < 0)
            {
                message = ToolCompatibility.UnsupportedMessage;
            }
            else if (compatibilityCode == 0 && !string.IsNullOrWhiteSpace(status.ExecutablePath))
            {
                message = "无法确认 WeGame 助手版本，请确认安装完整；仍无法检测请联系作者。";
            }
            else
            {
                message = instruction;
            }

            bool readyToApply = !patchBusy
                && runningAsAdministrator
                && isCompatible
                && (hasSeenWeGameRunning || installVerified)
                && hasCurrentJson
                && hasConfirmedContent
                && !patchApplied;

            SemanticTone tone;
            if (!runningAsAdministrator || compatibilityCode < 0)
            {
                tone = SemanticTone.Danger;
            }
            else if (patchApplied || readyToApply)
            {
                tone = SemanticTone.Success;
            }
            else if (patchBusy)
            {
                tone = SemanticTone.Accent;
            }
            else
            {
                tone = SemanticTone.Warning;
            }

            string applyBlock = WorkflowGuide.GetApplyBlockMessage(
                status.IsRunning,
                hasSeenWeGameRunning,
                hasCurrentJson,
                hasConfirmedContent,
                patchBusy,
                installVerified);

            string applyTip = compatibilityCode < 0
                ? ToolCompatibility.UnsupportedMessage
                : (compatibilityCode == 0
                    ? "尚未确认 WeGame 和助手版本。"
                    : (applyBlock == null ? "当前顺序正确，可以安装强力覆盖。" : applyBlock.Replace("\r\n", " ")));

            return new WorkflowPresentation
            {
                Message = message,
                Tone = tone,
                ReadyToApply = readyToApply,
                ApplyTooltip = applyTip
            };
        }

        public static StatusBadgePresentation BuildSafetyBadge(bool rulesReady, SafetyFinding finding)
        {
            if (!rulesReady || (finding != null && finding.Category == "安全规则不可用"))
            {
                return new StatusBadgePresentation("安全检查：规则不可用", SemanticTone.Danger);
            }
            if (finding != null)
            {
                return new StatusBadgePresentation(
                    "安全检查：第" + finding.LineNumber + "条需修改（" + finding.Category + "）",
                    SemanticTone.Danger);
            }
            return new StatusBadgePresentation("安全检查：通过", SemanticTone.Success);
        }

        public static StatusBadgePresentation BuildCompatibilityBadge(int compatibilityCode)
        {
            if (compatibilityCode == 1)
            {
                return new StatusBadgePresentation("校验：通过", SemanticTone.Success);
            }
            if (compatibilityCode == 2)
            {
                return new StatusBadgePresentation("校验：强行兼容", SemanticTone.Success, "检测到新版客户端，页面语义锚点匹配成功，已自动启用特征强行兼容");
            }
            if (compatibilityCode < 0)
            {
                return new StatusBadgePresentation("校验：不适用", SemanticTone.Danger);
            }
            return new StatusBadgePresentation("校验：无法确认", SemanticTone.Warning);
        }

        public static string FormatSyncStage(string stage)
        {
            switch (stage)
            {
                case "query": return "读取工具内容";
                case "login": return "登录初始化";
                case "read": return "读取当前内容";
                case "decode": return "解析当前内容";
                case "save": return "保存内容";
                case "readback": return "保存后回读";
                case "compare": return "内容比对";
                case "verified": return "核对完成";
                default: return "未知阶段";
            }
        }

        public static string ShortHash(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return "未知";
            }
            return value.Length <= 12 ? value : value.Substring(0, 12);
        }
    }
}
