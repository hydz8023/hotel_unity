using System.Text;
using System.Text.Json;

// 把 InnShellLayout 的零件表 dump 成 JSON，供 Tools/bake_inn_shell_scene.py 烘焙场景、
// Tools/preview_inn_shell.py 画等距预览。
// 两边读同一张表：场景烘焙（静态 YAML）与运行时扩建共用这份几何。

int w = args.Length > 0 ? int.Parse(args[0]) : 5;
int h = args.Length > 1 ? int.Parse(args[1]) : 5;
string outPath = args.Length > 2 ? args[2] : "inn_shell.json";

var parts = InnShellLayout.Build(w, h, 1f);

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

var doc = new Dictionary<string, object>
{
    ["gridW"] = w,
    ["gridH"] = h,
    ["parts"] = list,
};

var json = JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = false });
File.WriteAllText(outPath, json, new UTF8Encoding(false));
Console.WriteLine($"{parts.Count} parts -> {outPath}");
