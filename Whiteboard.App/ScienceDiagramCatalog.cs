using System;
using System.Collections.Generic;
using System.Linq;

namespace Whiteboard.App
{
    internal sealed class ScienceDiagram
    {
        public string Id { get; set; }
        public string Category { get; set; }
        public string Name { get; set; }
        public string Description { get; set; }
    }

    internal static class ScienceDiagramCatalog
    {
        private static readonly ScienceDiagram[] Diagrams =
        {
            Item("circuit-symbols", "电路元件", "常用元件符号", "电池、电阻、灯泡、开关、电流表和电压表的规范符号。"),
            Item("series-circuit", "电路元件", "串联电路", "包含电池、开关、电阻和灯泡的闭合回路示意。"),
            Item("parallel-circuit", "电路元件", "并联电路", "包含两条支路和电流方向的并联回路示意。"),
            Item("convex-lens", "光学演示", "凸透镜成像", "主光轴、焦点、物体及三条典型光线。"),
            Item("plane-mirror", "光学演示", "平面镜反射", "显示入射光线、法线和反射光线。"),
            Item("refraction", "光学演示", "光的折射", "显示界面法线，以及光从空气进入水中的传播方向。"),
            Item("free-body", "力学示意", "物体受力分析", "展示支持力、重力、拉力和摩擦力的方向。"),
            Item("lever", "力学示意", "杠杆平衡", "支点、动力、阻力和对应力臂的示意。"),
            Item("pulley", "力学示意", "滑轮组", "定滑轮、动滑轮、承重绳段和提升方向示意。"),
            Item("beaker", "实验器材", "烧杯", "烧杯、液面和体积刻度。"),
            Item("test-tube", "实验器材", "试管", "带液体的试管和夹持位置。"),
            Item("flask", "实验器材", "锥形瓶", "瓶口、瓶颈、锥形瓶身及液面。"),
            Item("cylinder", "实验器材", "量筒", "量筒和主刻度线。"),
            Item("burner", "实验器材", "酒精灯", "灯芯、火焰、灯帽和灯身。"),
            Item("heating", "实验器材", "简易加热装置", "铁架台、烧瓶、石棉网、三脚架和酒精灯。")
        };

        public static IReadOnlyList<string> Categories => Diagrams.Select(item => item.Category)
            .Distinct(StringComparer.Ordinal).ToArray();

        public static IReadOnlyList<ScienceDiagram> InCategory(string category) => Diagrams
            .Where(item => string.Equals(item.Category, category, StringComparison.Ordinal)).ToArray();

        public static ScienceDiagram Find(string id) => Diagrams.FirstOrDefault(item =>
            string.Equals(item.Id, id, StringComparison.Ordinal));

        private static ScienceDiagram Item(string id, string category, string name, string description) =>
            new ScienceDiagram { Id = id, Category = category, Name = name, Description = description };
    }
}
