using System;
using System.Collections.Generic;
using System.Linq;
using Whiteboard.Core.Models;

namespace Whiteboard.App
{
    internal static class ScienceDiagramBuilder
    {
        private const double DesignWidth = 600;
        private const double DesignHeight = 400;
        private const string Ink = "#FF33465E";
        private const string Blue = "#FF3978B8";
        private const string Red = "#FFD65353";
        private const string Green = "#FF38906B";
        private const string PaleBlue = "#FFEAF4FC";
        private const string PaleYellow = "#FFFFF4D8";

        public static List<BoardElement> Create(string diagramId, double canvasWidth, double canvasHeight,
            bool groupElements = true)
        {
            ScienceDiagram diagram = ScienceDiagramCatalog.Find(diagramId);
            if (diagram == null) throw new ArgumentException("未知的理科图示。", nameof(diagramId));

            var elements = new List<BoardElement>();
            switch (diagramId)
            {
                case "circuit-symbols": AddCircuitSymbols(elements); break;
                case "series-circuit": AddSeriesCircuit(elements); break;
                case "parallel-circuit": AddParallelCircuit(elements); break;
                case "convex-lens": AddConvexLens(elements); break;
                case "plane-mirror": AddPlaneMirror(elements); break;
                case "refraction": AddRefraction(elements); break;
                case "free-body": AddFreeBody(elements); break;
                case "lever": AddLever(elements); break;
                case "pulley": AddPulley(elements); break;
                case "beaker": AddBeaker(elements); break;
                case "test-tube": AddTestTube(elements); break;
                case "flask": AddFlask(elements); break;
                case "cylinder": AddCylinder(elements); break;
                case "burner": AddBurner(elements); break;
                case "heating": AddHeatingSetup(elements); break;
                default: throw new ArgumentException("未知的理科图示。", nameof(diagramId));
            }

            FitToCanvas(elements, canvasWidth, canvasHeight, groupElements);
            return elements;
        }

        private static void AddCircuitSymbols(ICollection<BoardElement> items)
        {
            AddText(items, "常用电路元件符号", 104, 20, 392, 34, 24, Ink, true);
            AddBattery(items, 92, 92, 150, 0.9);
            AddText(items, "电池", 75, 135, 120, 28, 17, Ink);
            AddResistor(items, 326, 91, 132, 36);
            AddText(items, "电阻", 329, 135, 120, 28, 17, Ink);
            AddLamp(items, 150, 213, 42);
            AddText(items, "灯泡", 112, 257, 120, 28, 17, Ink);
            AddSwitch(items, 374, 234, false);
            AddText(items, "开关", 337, 275, 120, 28, 17, Ink);
            AddMeter(items, 177, 337, "A", "电流表", Green);
            AddMeter(items, 416, 337, "V", "电压表", Blue);
        }

        private static void AddSeriesCircuit(ICollection<BoardElement> items)
        {
            AddText(items, "串联电路", 238, 18, 160, 36, 23, Ink, true);
            AddLine(items, 96, 116, 120, 116, Blue);
            AddSwitch(items, 178, 116, true, Blue);
            AddLine(items, 236, 116, 296, 116, Blue);
            AddResistor(items, 296, 98, 100, 36, Blue);
            AddLine(items, 396, 116, 454, 116, Blue);
            AddLine(items, 454, 116, 454, 290, Blue);
            AddLamp(items, 454, 203, 35, Blue);
            AddLine(items, 454, 290, 96, 290, Blue);
            AddCellVertical(items, 96, 172, Green);
            AddText(items, "S", 158, 137, 40, 26, 16, Ink, true);
            AddText(items, "R", 325, 137, 40, 28, 18, Ink);
            AddText(items, "L", 487, 187, 40, 28, 18, Ink);
            AddArrow(items, 148, 116, 171, 116, Red);
            AddArrow(items, 454, 254, 454, 277, Red);
        }

        private static void AddParallelCircuit(ICollection<BoardElement> items)
        {
            AddText(items, "并联电路", 238, 18, 160, 36, 23, Ink, true);
            AddLine(items, 102, 105, 490, 105, Blue);
            AddLine(items, 102, 300, 490, 300, Blue);
            AddCellVertical(items, 102, 166, Green, 105, 300);
            AddLine(items, 490, 105, 490, 300, Blue);
            AddLine(items, 286, 105, 286, 145, Blue);
            AddResistor(items, 268, 145, 36, 92, Blue);
            AddLine(items, 286, 237, 286, 300, Blue);
            AddLine(items, 416, 105, 416, 150, Blue);
            AddLamp(items, 416, 194, 36, Blue);
            AddLine(items, 416, 238, 416, 300, Blue);
            AddText(items, "R₁", 310, 178, 48, 28, 17, Ink);
            AddText(items, "L₂", 455, 183, 48, 28, 17, Ink);
            AddArrow(items, 162, 105, 185, 105, Red);
            AddArrow(items, 286, 126, 286, 146, Red);
            AddArrow(items, 416, 126, 416, 148, Red);
        }

        private static void AddConvexLens(ICollection<BoardElement> items)
        {
            AddText(items, "凸透镜成像", 206, 17, 188, 36, 23, Ink, true);
            AddLine(items, 62, 222, 540, 222, "#FF8896A8", 1.5);
            AddEllipse(items, 290, 82, 22, 280, PaleBlue, Blue, 2.5);
            AddLine(items, 230, 204, 230, 240, Ink, 1.5);
            AddLine(items, 370, 204, 370, 240, Ink, 1.5);
            AddText(items, "F", 216, 242, 30, 26, 15, Ink);
            AddText(items, "F", 356, 242, 30, 26, 15, Ink);
            AddArrow(items, 150, 222, 150, 112, Green);
            AddText(items, "物体", 122, 77, 60, 25, 15, Ink);
            AddArrow(items, 450, 222, 450, 292, Green);
            AddText(items, "像", 438, 297, 40, 25, 15, Ink);
            AddLine(items, 150, 112, 300, 112, Red, 2);
            AddArrow(items, 300, 112, 450, 292, Red, 2);
            AddLine(items, 150, 112, 300, 222, "#FFE4A33B", 2);
            AddArrow(items, 300, 222, 450, 292, "#FFE4A33B", 2);
            AddLine(items, 150, 222, 300, 222, "#FF8A65A4", 2);
            AddArrow(items, 300, 222, 450, 292, "#FF8A65A4", 2);
            AddText(items, "主光軸", 505, 230, 70, 25, 14, "#FF687386");
        }

        private static void AddPlaneMirror(ICollection<BoardElement> items)
        {
            AddText(items, "平面镜反射", 205, 17, 190, 36, 23, Ink, true);
            AddLine(items, 104, 315, 490, 315, "#FFDDE2E8", 1);
            AddLine(items, 310, 102, 310, 310, Blue, 5);
            AddLine(items, 300, 106, 320, 94, "#FF7B91A7", 2);
            AddLine(items, 300, 124, 320, 112, "#FF7B91A7", 2);
            AddLine(items, 300, 142, 320, 130, "#FF7B91A7", 2);
            AddLine(items, 310, 214, 310, 322, "#FF8D9AA9", 1.5, dash: BoardLineDashStyle.Dashed);
            AddArrow(items, 126, 98, 310, 214, Red, 3);
            AddArrow(items, 310, 214, 494, 98, Green, 3);
            AddText(items, "入射光线", 94, 70, 105, 25, 15, Red);
            AddText(items, "反射光线", 425, 70, 112, 25, 15, Green);
            AddText(items, "法线", 321, 263, 55, 25, 14, "#FF687386");
            AddAngleMark(items, 250, 180, 44, 28);
            AddAngleMark(items, 324, 180, 44, 28);
            AddText(items, "θᵢ = θᵣ", 250, 330, 110, 28, 19, Ink, true);
        }

        private static void AddRefraction(ICollection<BoardElement> items)
        {
            AddText(items, "光的折射", 236, 17, 128, 36, 23, Ink, true);
            AddRectangle(items, 76, 205, 448, 142, "#FFF1F8FC", "#FFCADCE8", 1);
            AddLine(items, 76, 205, 524, 205, Blue, 2.5);
            AddLine(items, 300, 78, 300, 350, "#FF8796A9", 1.5, dash: BoardLineDashStyle.Dashed);
            AddArrow(items, 142, 74, 300, 205, Red, 3);
            AddArrow(items, 300, 205, 386, 332, Green, 3);
            AddArrow(items, 300, 205, 450, 112, "#FF8A65A4", 2.5);
            AddText(items, "空气", 98, 165, 74, 26, 17, Ink);
            AddText(items, "水", 98, 298, 74, 26, 17, Blue);
            AddText(items, "法线", 309, 86, 60, 25, 14, "#FF687386");
            AddText(items, "入射光", 137, 45, 86, 24, 14, Red);
            AddText(items, "折射光", 382, 333, 86, 24, 14, Green);
        }

        private static void AddFreeBody(ICollection<BoardElement> items)
        {
            AddText(items, "物体受力分析", 198, 17, 204, 36, 23, Ink, true);
            AddLine(items, 98, 303, 502, 303, Ink, 2.5);
            AddRectangle(items, 254, 185, 104, 95, PaleYellow, Ink, 2.5);
            AddText(items, "物体", 276, 215, 60, 32, 18, Ink, true, true);
            AddArrow(items, 306, 185, 306, 104, Blue, 3);
            AddText(items, "支持力 N", 318, 115, 112, 28, 17, Blue);
            AddArrow(items, 306, 280, 306, 365, Red, 3);
            AddText(items, "重力 G", 320, 343, 92, 28, 17, Red);
            AddArrow(items, 358, 224, 458, 224, Green, 3);
            AddText(items, "拉力 F", 402, 190, 90, 28, 17, Green);
            AddArrow(items, 254, 248, 156, 248, "#FF8A65A4", 3);
            AddText(items, "摩擦力 f", 120, 210, 112, 28, 17, "#FF8A65A4");
        }

        private static void AddLever(ICollection<BoardElement> items)
        {
            AddText(items, "杠杆平衡", 232, 17, 136, 36, 23, Ink, true);
            AddLine(items, 92, 237, 510, 237, Ink, 7);
            AddPolygon(items, new[] { 275d, 237, 325, 237, 300, 182 }, PaleBlue, Blue, 2.5);
            AddRectangle(items, 119, 157, 62, 78, PaleYellow, Ink, 2);
            AddText(items, "阻力物", 111, 126, 82, 25, 14, Ink);
            AddArrow(items, 150, 80, 150, 142, Red, 3);
            AddText(items, "阻力 F₂", 87, 54, 112, 26, 17, Red);
            AddArrow(items, 468, 334, 468, 263, Green, 3);
            AddText(items, "动力 F₁", 424, 343, 112, 26, 17, Green);
            AddLine(items, 150, 271, 150, 286, "#FF7A8FA8", 1.5, dash: BoardLineDashStyle.Dashed);
            AddLine(items, 300, 271, 300, 286, "#FF7A8FA8", 1.5, dash: BoardLineDashStyle.Dashed);
            AddLine(items, 468, 271, 468, 286, "#FF7A8FA8", 1.5, dash: BoardLineDashStyle.Dashed);
            AddLine(items, 150, 282, 300, 282, Blue, 1.5, doubleArrow: true);
            AddLine(items, 300, 282, 468, 282, Blue, 1.5, doubleArrow: true);
            AddText(items, "阻力臂", 197, 291, 72, 24, 14, Blue);
            AddText(items, "动力臂", 349, 291, 72, 24, 14, Blue);
            AddText(items, "支点", 277, 245, 52, 24, 14, Ink);
        }

        private static void AddPulley(ICollection<BoardElement> items)
        {
            AddText(items, "滑轮组", 246, 17, 108, 36, 23, Ink, true);
            AddLine(items, 165, 78, 435, 78, Ink, 8);
            AddRectangle(items, 214, 82, 170, 15, "#FFDDE2E8", Ink, 1.5);
            AddLine(items, 310, 96, 310, 116, Ink, 2.5);
            AddEllipse(items, 270, 116, 80, 80, PaleBlue, Blue, 3);
            AddLine(items, 270, 156, 270, 306, Red, 2.5);
            AddLine(items, 350, 156, 350, 306, Red, 2.5);
            AddLine(items, 270, 156, 310, 116, Red, 2.5);
            AddLine(items, 310, 116, 350, 156, Red, 2.5);
            AddEllipse(items, 260, 255, 100, 100, PaleYellow, Ink, 3);
            AddLine(items, 310, 355, 310, 370, Ink, 2.5);
            AddRectangle(items, 274, 370, 72, 24, PaleYellow, Ink, 2);
            AddLine(items, 350, 156, 448, 156, Red, 2.5);
            AddArrow(items, 448, 156, 448, 82, Green, 3);
            AddText(items, "定滑轮", 417, 48, 78, 25, 15, Ink);
            AddText(items, "动滑轮", 262, 212, 96, 25, 15, Ink);
            AddText(items, "提升方向", 455, 95, 96, 25, 14, Green);
        }

        private static void AddBeaker(ICollection<BoardElement> items)
        {
            AddText(items, "烧杯", 260, 20, 80, 34, 23, Ink, true);
            AddPolygon(items, new[] { 194d, 226, 406, 226, 406, 314, 386, 334, 214, 334, 194, 314 },
                "#FFD9EDF8", "#FFD9EDF8", 1);
            AddPolyline(items, new[] { 190d, 103, 190, 315, 212, 338, 388, 338, 410, 315, 410, 103 }, null, Ink, 3);
            AddLine(items, 174, 102, 426, 102, Ink, 3);
            AddLine(items, 198, 226, 402, 226, Blue, 2);
            for (int index = 0; index < 5; index++)
                AddLine(items, 376, 142 + index * 28, 402, 142 + index * 28, Ink, 1.5);
            AddText(items, "液面", 407, 215, 58, 24, 14, Blue);
        }

        private static void AddTestTube(ICollection<BoardElement> items)
        {
            AddText(items, "试管", 260, 20, 80, 34, 23, Ink, true);
            AddPolygon(items, new[] { 251d, 247, 349, 247, 349, 273, 345, 298, 332, 317,
                315, 327, 285, 327, 268, 317, 255, 298, 251, 273 }, "#FFD9EDF8", "#FFD9EDF8", 1);
            AddLine(items, 238, 92, 362, 92, Ink, 3);
            AddPolyline(items, new[] { 248d, 92, 248, 273, 252, 300, 266, 320, 284, 330,
                316, 330, 334, 320, 348, 300, 352, 273, 352, 92 }, null, Blue, 3);
            AddLine(items, 250, 245, 350, 245, "#FF6FA6CA", 2);
            AddLine(items, 218, 162, 266, 162, Green, 8);
            AddText(items, "液面", 362, 234, 64, 24, 14, Blue);
        }

        private static void AddFlask(ICollection<BoardElement> items)
        {
            AddText(items, "锥形瓶", 244, 20, 112, 34, 23, Ink, true);
            AddPolygon(items, new[] { 245d, 255, 355, 255, 328, 309, 272, 309 },
                "#FFD9EDF8", "#FFD9EDF8", 1);
            AddPolyline(items, new[] { 266d, 92, 334, 92, 334, 168, 396, 294, 396, 320,
                204, 320, 204, 294, 266, 168, 266, 92 }, null, Blue, 3);
            AddLine(items, 266, 92, 334, 92, Ink, 3);
            AddLine(items, 240, 254, 360, 254, "#FF6FA6CA", 2);
            AddText(items, "液体", 269, 276, 62, 24, 14, Blue);
        }

        private static void AddCylinder(ICollection<BoardElement> items)
        {
            AddText(items, "量筒", 260, 20, 80, 34, 23, Ink, true);
            AddEllipse(items, 240, 82, 120, 25, PaleBlue, Blue, 2.5);
            AddLine(items, 240, 94, 240, 326, Blue, 2.5);
            AddLine(items, 360, 94, 360, 326, Blue, 2.5);
            AddEllipse(items, 240, 313, 120, 26, PaleBlue, Blue, 2.5);
            for (int index = 0; index < 8; index++)
            {
                int y = 126 + index * 24;
                int length = index % 2 == 0 ? 48 : 30;
                AddLine(items, 360 - length, y, 360, y, Ink, 1.5);
            }
            AddText(items, "mL", 286, 348, 42, 23, 15, Ink);
        }

        private static void AddBurner(ICollection<BoardElement> items)
        {
            AddText(items, "酒精灯", 242, 20, 116, 34, 23, Ink, true);
            AddPolygon(items, new[] { 288d, 137, 269, 102, 288, 53, 308, 102, 292, 137 },
                "#FFFFD778", "#FFE29B32", 2);
            AddLine(items, 300, 137, 300, 173, Ink, 4);
            AddEllipse(items, 235, 168, 130, 54, PaleYellow, Ink, 2.5);
            AddRectangle(items, 245, 193, 110, 136, "#FFFFF8E7", Ink, 2.5);
            AddLine(items, 245, 225, 355, 225, "#FFD3B35E", 1.5);
            AddEllipse(items, 231, 316, 138, 35, "#FFE6EAF0", Ink, 2.5);
            AddText(items, "酒精", 266, 260, 68, 25, 15, Ink);
        }

        private static void AddHeatingSetup(ICollection<BoardElement> items)
        {
            AddText(items, "简易加热装置", 190, 17, 220, 36, 23, Ink, true);
            AddLine(items, 128, 72, 128, 344, Ink, 5);
            AddLine(items, 96, 344, 166, 344, Ink, 5);
            AddEllipse(items, 115, 66, 26, 26, PaleBlue, Ink, 2);
            AddLine(items, 128, 82, 310, 82, Ink, 3);
            AddLine(items, 310, 82, 310, 137, Ink, 2.5);
            AddEllipse(items, 272, 125, 76, 28, PaleBlue, Blue, 2.5);
            AddLine(items, 272, 139, 272, 198, Blue, 2.5);
            AddLine(items, 348, 139, 348, 198, Blue, 2.5);
            AddLine(items, 272, 198, 282, 216, Blue, 2.5);
            AddLine(items, 348, 198, 338, 216, Blue, 2.5);
            AddLine(items, 282, 216, 338, 216, Blue, 2.5);
            AddLine(items, 225, 222, 395, 222, Ink, 4);
            for (int index = 0; index < 6; index++)
                AddLine(items, 240 + index * 28, 216, 240 + index * 28, 228, "#FF8290A1", 1.5);
            AddLine(items, 254, 238, 366, 238, Ink, 3);
            AddLine(items, 267, 238, 234, 342, Ink, 3);
            AddLine(items, 351, 238, 384, 342, Ink, 3);
            AddLine(items, 254, 238, 254, 342, Ink, 3);
            AddSmallBurner(items, 310, 253);
            AddText(items, "铁架台", 66, 176, 80, 24, 14, Ink);
            AddText(items, "石棉网", 394, 208, 78, 24, 14, Ink);
            AddText(items, "酒精灯", 374, 302, 80, 24, 14, Ink);
        }

        private static void AddSmallBurner(ICollection<BoardElement> items, double centerX, double top)
        {
            AddPolygon(items, new[] { centerX, top, centerX - 13, top + 24, centerX - 7, top + 43,
                centerX + 7, top + 43, centerX + 13, top + 24 }, "#FFFFD778", "#FFE29B32", 1.5);
            AddLine(items, centerX, top + 38, centerX, top + 49, Ink, 3);
            AddEllipse(items, centerX - 38, top + 45, 76, 22, PaleYellow, Ink, 2);
            AddRectangle(items, centerX - 30, top + 57, 60, 46, "#FFFFF8E7", Ink, 2);
            AddEllipse(items, centerX - 35, top + 95, 70, 18, "#FFE6EAF0", Ink, 2);
        }

        private static void AddCellVertical(ICollection<BoardElement> items, double centerX,
            double top, string color, double topRail = 116, double bottomRail = 290)
        {
            AddLine(items, centerX, topRail, centerX, top, Blue);
            AddLine(items, centerX - 18, top, centerX + 18, top, color, 3);
            AddLine(items, centerX - 9, top + 24, centerX + 9, top + 24, color, 3);
            AddLine(items, centerX, top + 24, centerX, bottomRail, Blue);
            AddText(items, "+", centerX + 24, top - 10, 20, 22, 14, color, true);
            AddText(items, "−", centerX + 24, top + 20, 20, 22, 14, color, true);
        }

        private static void AddBattery(ICollection<BoardElement> items, double centerX, double top,
            double height, double scale, string color = Ink)
        {
            double middle = top + height / 2;
            AddLine(items, centerX - 30 * scale, top, centerX + 30 * scale, top, color, 3);
            AddLine(items, centerX - 15 * scale, middle, centerX + 15 * scale, middle, color, 3);
            AddLine(items, centerX - 30 * scale, top, centerX - 30 * scale, middle, color, 2);
            AddLine(items, centerX + 30 * scale, middle, centerX + 30 * scale, top + height, color, 2);
            AddText(items, "+", centerX + 38 * scale, top + 3, 20, 24, 15, color, true);
            AddText(items, "−", centerX + 38 * scale, middle + 5, 20, 24, 15, color, true);
        }

        private static void AddResistor(ICollection<BoardElement> items, double left, double top,
            double width, double height, string color = Ink)
        {
            double middle = top + height / 2;
            AddLine(items, left - 24, middle, left, middle, color);
            AddLine(items, left + width, middle, left + width + 24, middle, color);
            AddPolyline(items, new[] { left, middle, left + width * .15, top, left + width * .3, middle,
                left + width * .45, top, left + width * .6, middle, left + width * .75, top,
                left + width * .9, middle, left + width, middle }, null, color, 2.5);
        }

        private static void AddLamp(ICollection<BoardElement> items, double centerX, double centerY,
            double radius, string color = Ink)
        {
            AddEllipse(items, centerX - radius, centerY - radius, radius * 2, radius * 2,
                "#FFFFFFFF", color, 2.5);
            AddLine(items, centerX - radius * .5, centerY - radius * .5,
                centerX + radius * .5, centerY + radius * .5, color, 2);
            AddLine(items, centerX + radius * .5, centerY - radius * .5,
                centerX - radius * .5, centerY + radius * .5, color, 2);
        }

        private static void AddSwitch(ICollection<BoardElement> items, double centerX, double centerY,
            bool closed, string color = Ink)
        {
            AddEllipse(items, centerX - 34, centerY - 5, 10, 10, color, color, 1);
            AddEllipse(items, centerX + 24, centerY - 5, 10, 10, color, color, 1);
            AddLine(items, centerX - 29, centerY, centerX + (closed ? 29 : 19),
                centerY + (closed ? 0 : -22), color, 3);
            AddLine(items, centerX - 58, centerY, centerX - 29, centerY, color, 2);
            AddLine(items, centerX + 29, centerY, centerX + 58, centerY, color, 2);
        }

        private static void AddMeter(ICollection<BoardElement> items, double centerX, double centerY,
            string symbol, string label, string color)
        {
            AddEllipse(items, centerX - 27, centerY - 27, 54, 54, "#FFFFFFFF", color, 2.5);
            AddText(items, symbol, centerX - 16, centerY - 19, 32, 38, 24, color, true, true);
            AddText(items, label, centerX - 62, centerY + 31, 124, 26, 15, Ink);
        }

        private static void AddAngleMark(ICollection<BoardElement> items, double left, double top,
            double width, double height)
        {
            AddPolyline(items, new[] { left, top + height, left, top + height * .65,
                left + width * .35, top + height * .65 }, null, "#FF77869A", 1.5);
        }

        private static void AddLine(ICollection<BoardElement> items, double x1, double y1, double x2,
            double y2, string color, double thickness = 2, bool arrow = false,
            bool doubleArrow = false, BoardLineDashStyle dash = BoardLineDashStyle.Solid)
        {
            BoardElementType type = arrow ? BoardElementType.Arrow : BoardElementType.Line;
            BoardElement line = BoardElement.CreateShape(type, Math.Min(x1, x2), Math.Min(y1, y2));
            line.Width = Math.Max(1, Math.Abs(x2 - x1));
            line.Height = Math.Max(1, Math.Abs(y2 - y1));
            line.LineStartX = x1 <= x2 ? 0 : 1;
            line.LineEndX = x1 <= x2 ? 1 : 0;
            line.LineStartY = y1 <= y2 ? 0 : 1;
            line.LineEndY = y1 <= y2 ? 1 : 0;
            if (Math.Abs(x2 - x1) < 0.001) line.LineStartX = line.LineEndX = .5;
            if (Math.Abs(y2 - y1) < 0.001) line.LineStartY = line.LineEndY = .5;
            line.FillColor = color;
            line.StrokeThickness = thickness;
            line.LineDashStyle = dash;
            if (doubleArrow) line.LineStartHead = BoardLineHeadStyle.Triangle;
            items.Add(line);
        }

        private static void AddArrow(ICollection<BoardElement> items, double x1, double y1, double x2,
            double y2, string color, double thickness = 2.5) =>
            AddLine(items, x1, y1, x2, y2, color, thickness, arrow: true);

        private static void AddRectangle(ICollection<BoardElement> items, double left, double top,
            double width, double height, string fill, string stroke, double thickness)
        {
            BoardElement shape = BoardElement.CreateShape(BoardElementType.Rectangle, left, top);
            shape.Width = width;
            shape.Height = height;
            shape.FillColor = fill;
            shape.StrokeThickness = thickness;
            shape.Appearance = new ShapeAppearance { Outline = stroke, Thickness = thickness };
            items.Add(shape);
        }

        private static void AddEllipse(ICollection<BoardElement> items, double left, double top,
            double width, double height, string fill, string stroke, double thickness)
        {
            BoardElement shape = BoardElement.CreateShape(BoardElementType.Ellipse, left, top);
            shape.Width = width;
            shape.Height = height;
            shape.FillColor = fill;
            shape.StrokeThickness = thickness;
            shape.Appearance = new ShapeAppearance { Outline = stroke, Thickness = thickness };
            items.Add(shape);
        }

        private static void AddPolygon(ICollection<BoardElement> items, IReadOnlyList<double> coordinates,
            string fill, string stroke, double thickness)
        {
            BoardElement shape = CreatePath(coordinates, true, fill, stroke, thickness);
            items.Add(shape);
        }

        private static void AddPolyline(ICollection<BoardElement> items, IReadOnlyList<double> coordinates,
            string fill, string stroke, double thickness)
        {
            BoardElement shape = CreatePath(coordinates, false, fill, stroke, thickness);
            items.Add(shape);
        }

        private static BoardElement CreatePath(IReadOnlyList<double> coordinates, bool closed,
            string fill, string stroke, double thickness)
        {
            double left = coordinates.Where((value, index) => index % 2 == 0).Min();
            double right = coordinates.Where((value, index) => index % 2 == 0).Max();
            double top = coordinates.Where((value, index) => index % 2 != 0).Min();
            double bottom = coordinates.Where((value, index) => index % 2 != 0).Max();
            double width = Math.Max(1, right - left);
            double height = Math.Max(1, bottom - top);
            var points = new List<MotionPoint>();
            for (int index = 0; index + 1 < coordinates.Count; index += 2)
                points.Add(new MotionPoint
                {
                    X = (coordinates[index] - left) / width,
                    Y = (coordinates[index + 1] - top) / height
                });
            if (closed) points.Add(new MotionPoint { X = points[0].X, Y = points[0].Y });
            var shape = BoardElement.CreateVector(new VectorShape
            {
                Kind = closed ? VectorKind.Polygon : VectorKind.Polyline,
                Points = points
            }, left, top);
            shape.Width = width;
            shape.Height = height;
            shape.FillColor = closed ? fill : stroke;
            shape.StrokeThickness = thickness;
            if (closed) shape.Appearance = new ShapeAppearance { Outline = stroke, Thickness = thickness };
            return shape;
        }

        private static void AddText(ICollection<BoardElement> items, string value, double left,
            double top, double width, double height, double fontSize, string color,
            bool bold = false, bool center = false)
        {
            BoardElement text = BoardElement.CreateText(left, top);
            text.Content = value;
            text.Width = width;
            text.Height = height;
            text.FontFamily = "Microsoft YaHei UI";
            text.FontSize = fontSize;
            text.TextColor = color;
            text.IsBold = bold;
            text.TextVerticalAlignment = BoardTextVerticalAlignment.Center;
            if (center)
                text.RichText = new BoardRichText
                {
                    Paragraphs = new List<BoardTextParagraph>
                    {
                        new BoardTextParagraph
                        {
                            Alignment = BoardTextAlignment.Center,
                            Runs = new List<BoardTextRun> { new BoardTextRun { Text = value, FontSize = fontSize,
                                FontFamily = text.FontFamily, Color = color, Bold = bold } }
                        }
                    }
                };
            items.Add(text);
        }

        private static void FitToCanvas(IList<BoardElement> elements, double canvasWidth,
            double canvasHeight, bool groupElements)
        {
            double scale = Math.Min(1, Math.Min(Math.Max(.1, (canvasWidth - 50) / DesignWidth),
                Math.Max(.1, (canvasHeight - 50) / DesignHeight)));
            double left = Math.Max(0, (canvasWidth - DesignWidth * scale) / 2);
            double top = Math.Max(0, (canvasHeight - DesignHeight * scale) / 2);
            string groupId = groupElements ? Guid.NewGuid().ToString("N") : null;
            foreach (BoardElement element in elements)
            {
                element.Left = left + element.Left * scale;
                element.Top = top + element.Top * scale;
                element.Width *= scale;
                element.Height *= scale;
                element.StrokeThickness *= scale;
                if (element.Type == BoardElementType.Text) element.FontSize *= scale;
                element.GroupId = groupId;
            }
        }
    }
}
