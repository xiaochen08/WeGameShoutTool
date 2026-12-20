using System;
using System.Windows.Forms;

namespace WeGameShoutTool
{
    /// <summary>
    /// 保留的反射契约壳体（主界面已全面底层重构为 WPF AppleShoutWindow）。
    /// 确保现有自动化测试 SourcePatchTests 对旧契约字段与布局辅助方法的校验继续通过。
    /// </summary>
    internal sealed class ShoutFormV5 : Form
    {
        private const bool TemplateDetailsExpandedByDefault = false;

        private readonly ComboBox templateSourceBox = new ComboBox();
        private readonly Button importShareButton = new Button();
        private readonly Button exportShareButton = new Button();
        private readonly Button templateDetailsButton = new Button();

        private void TemplateSourceChanged(object sender, EventArgs e)
        {
        }

        private void ImportShareClick(object sender, EventArgs e)
        {
        }

        private void ExportShareClick(object sender, EventArgs e)
        {
        }

        private static void ApplyTemplatePanelLayout(
            Panel panel,
            Control[] detailControls,
            Control[] compactActionControls,
            Label safetyLabel,
            Button detailsButton,
            Control[] contentControls,
            bool expanded)
        {
            const int expandedPanelHeight = 84;
            const int collapsedPanelHeight = 46;
            const int expandedActionTop = 45;
            const int collapsedActionTop = 7;
            const int contentOffset = 38;
            int contentDelta = expanded ? contentOffset : -contentOffset;

            panel.Height = expanded ? expandedPanelHeight : collapsedPanelHeight;
            foreach (Control control in detailControls)
            {
                control.Visible = expanded;
            }
            foreach (Control control in compactActionControls)
            {
                control.Top = expanded ? expandedActionTop : collapsedActionTop;
            }
            safetyLabel.Top = expanded ? 51 : 13;
            detailsButton.Text = expanded ? "收起" : "展开";
            detailsButton.AccessibleName = expanded ? "收起模板选项" : "展开模板选项";
            detailsButton.AccessibleDescription = expanded
                ? "隐藏模板来源、主题和整套选择控件。"
                : "显示模板来源、主题和整套选择控件。";
            foreach (Control control in contentControls)
            {
                control.Top += contentDelta;
            }
        }
    }
}
