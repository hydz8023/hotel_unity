using System.Text;
using System.Text.Json;

// 把 InnShellLayout 的零件表 dump 成 JSON，供 Tools/bake_inn_shell_environment.py 烘焙环境预制体、
// Tools/preview_inn_shell.py 画等距预览。
// 两边读同一张表：预制体烘焙（静态 YAML）与运行时扩建共用这份几何。
// 三区：parts = 大堂；zones = 二楼 / 后院（尺寸默认 5×5，与 InnZoneManager.DefaultZoneGridSize 一致）。

int w = args.Length > 0 ? int.Parse(args[0]) : 5;
int h = args.Length > 1 ? int.Parse(args[1]) : 5;
string outPath = args.Length > 2 ? args[2] : "inn_shell.json";
int zoneW = args.Length > 3 ? int.Parse(args[3]) : 5;
int zoneH = args.Length > 4 ? int.Parse(args[4]) : 5;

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

var hall = InnShellLayout.Build(w, h, 1f);
var second = InnShellLayout.BuildSecondFloor(zoneW, zoneH, 1f);
var courtyard = InnShellLayout.BuildCourtyard(zoneW, zoneH, 1f);

var doc = new Dictionary<string, object>
{
    ["gridW"] = w,
    ["gridH"] = h,
    ["parts"] = Dump(hall),
    ["zones"] = new List<Dictionary<string, object>>
    {
        new Dictionary<string, object> { ["name"] = "SecondFloor", ["zoneIndex"] = 1, ["w"] = zoneW, ["h"] = zoneH, ["parts"] = Dump(second) },
        new Dictionary<string, object> { ["name"] = "Courtyard", ["zoneIndex"] = 2, ["w"] = zoneW, ["h"] = zoneH, ["parts"] = Dump(courtyard) },
    },
};

var json = JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = false });
File.WriteAllText(outPath, json, new UTF8Encoding(false));
Console.WriteLine($"{hall.Count} + {second.Count} + {courtyard.Count} parts -> {outPath}");
