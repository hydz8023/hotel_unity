using System.Text;
using System.Text.Json;

// 把 InnShellLayout 的零件表 dump 成 JSON，供 Tools/bake_inn_shell_environment.py 烘焙环境预制体、
// Tools/preview_inn_shell.py 画等距预览。
// 两边读同一张表：预制体烘焙（静态 YAML）与运行时扩建共用这份几何。
// 三区：parts = 大堂；zones = 二楼 / 后院。尺寸与风格按参数传：
//   args: w h outPath [secondW secondH courtW courtH style]
// 默认 9×9 大堂 + 9×9 二楼 + 5×5 后院、style=0（清风），与 InnZoneManager.Default*Size 一致。

int w = args.Length > 0 ? int.Parse(args[0]) : 9;
int h = args.Length > 1 ? int.Parse(args[1]) : 9;
string outPath = args.Length > 2 ? args[2] : "inn_shell.json";
int secondW = args.Length > 3 ? int.Parse(args[3]) : 9;
int secondH = args.Length > 4 ? int.Parse(args[4]) : 9;
int courtW = args.Length > 5 ? int.Parse(args[5]) : 5;
int courtH = args.Length > 6 ? int.Parse(args[6]) : 5;
int style = args.Length > 7 ? int.Parse(args[7]) : 0;

static List<Dictionary<string, object>> Dump(List<ShellPart> parts)
{
    var list = new List<Dictionary<string, object>>();
    foreach (var p in parts)
    {
        list.Add(new Dictionary<string, object>
        {
            ["name"] = p.name,
            ["color"] = p.color,
            ["text"] = p.text,
            ["x"] = p.x, ["y"] = p.y, ["z"] = p.z,
            ["sx"] = p.sx, ["sy"] = p.sy, ["sz"] = p.sz,
            ["rx"] = p.rotX, ["ry"] = p.rotY, ["rz"] = p.rotZ,
        });
    }
    return list;
}

var hall = InnShellLayout.BuildFor(style, 0, w, h, 1f);
var second = InnShellLayout.BuildFor(style, 1, secondW, secondH, 1f);
var courtyard = InnShellLayout.BuildFor(style, 2, courtW, courtH, 1f);

var doc = new Dictionary<string, object>
{
    ["style"] = style,
    ["gridW"] = w,
    ["gridH"] = h,
    ["parts"] = Dump(hall),
    ["zones"] = new List<Dictionary<string, object>>
    {
        new Dictionary<string, object> { ["name"] = "SecondFloor", ["zoneIndex"] = 1, ["w"] = secondW, ["h"] = secondH, ["parts"] = Dump(second) },
        new Dictionary<string, object> { ["name"] = "Courtyard", ["zoneIndex"] = 2, ["w"] = courtW, ["h"] = courtH, ["parts"] = Dump(courtyard) },
    },
};

var json = JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = false });
File.WriteAllText(outPath, json, new UTF8Encoding(false));
Console.WriteLine($"{hall.Count} + {second.Count} + {courtyard.Count} parts -> {outPath}");
