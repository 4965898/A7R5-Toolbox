using Entry = A7R5Toolbox.WindowsStatus.Entry;

namespace A7R5Toolbox;

internal static class StatusChecks
{
    public static void Run(Action<bool, string> check)
    {
        // Pure simulated rows only. Never call WindowsStatus.Read from tests.
        static (string State, int Count, string Message) Read(params WindowsStatus.Entry[] rows) =>
            WindowsStatus.Evaluate(rows);

        var empty = Read();
        check(empty.State == "none" && empty.Count == 0, "空 PnP 列表没有 A7R V 条目");
        var one = Read(new Entry("ILCE-7RM5", true, 0));
        check(one.State == "found" && one.Count == 1, "单个正常 A7R V 条目");
        check(Read(new Entry(" sony ilce-7rm5 ", true, 0)).State == "found", "允许已知 Sony 前缀与大小写");
        var unrelated = Read(new Entry("ILCE-7RM5A", true, 0), new Entry("ILCE-7RM50", true, 0),
            new Entry("ILCE-7RM4", true, 0), new Entry("Other ILCE-7RM5", true, 0),
            new Entry("ILCE-7RM5 USB Device", true, 0), new Entry(null, true, 0));
        check(unrelated.State == "none" && unrelated.Count == 0, "拒绝相近型号、任意前后缀与缺失名称");
        check(Read(new Entry("ILCE-7RM5", false, 22)).State == "none", "忽略不在场的历史条目");
        var two = Read(new Entry("ILCE-7RM5", true, 0), new Entry("Sony ILCE-7RM5", true, 0));
        check(two.State == "multiple" && two.Count == 2, "多个条目不推断为一台可用相机");
        var issue = Read(new Entry("ILCE-7RM5", true, 0), new Entry("ILCE-7RM5", true, 28));
        check(issue.State == "issue" && issue.Count == 2, "多条目中异常优先");
        check(Read(new Entry("ILCE-7RM5", true, null)).State == "unknown", "缺少错误码不视为正常");
        check(Read(new Entry("ILCE-7RM5", null, 0)).State == "unknown", "缺少在场状态不视为正常");
        var uncertain = Read(new Entry("ILCE-7RM5", true, 0), new Entry("ILCE-7RM5", null, 0));
        check(uncertain.State == "unknown" && uncertain.Count == 2, "多条目中缺失状态仍需确认");
        check(Read(new Entry("ILCE-7RM5", null, 43)).State == "issue", "已知异常不被缺失在场状态掩盖");
        check(!one.Message.Contains("ILCE") && !one.Message.Contains("Sony") &&
            one.Message.Length < 40, "输出只包含简短聚合状态");
    }
}
