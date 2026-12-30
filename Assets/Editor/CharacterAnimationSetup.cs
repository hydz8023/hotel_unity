using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;

/// <summary>
/// 人物骨骼动画资产（2026-12-30）：Blender 导出的 14 件 FBX 都带同一套骨架
/// （Rig/Hips/Spine/Head/Arm.L/R/Forearm.L/R/Leg.L/R/Shin.L/R/Foot.L/R）与 12 个动作
/// （Walk / Idle / Climb / Carry / Serve / Cook / Sit / SitEat / PourTea / PourWater / Bow / Wipe）。
/// 这里从基准模型 char_guest_traveler.fbx 里取出这些 clip 复制成独立 .anim（骨骼路径所有模型一致，可共用），
/// 再搭一个共享 AnimatorController 放到 Resources：
///   Assets/Animations/Character&lt;动作&gt;.anim
///   Assets/Resources/CharacterLocomotion.controller（参数 Action：0 Idle … 11 Wipe；Speed：Walk/Carry 步频）
/// 运行时 CharacterAnim 挂到模型实例上按 CharacterAction 切换。
/// AssetRefreshRunner.Refresh 每次刷新都会调 Ensure()（缺件或 FBX 更新才重建）；也可手动菜单重建。
/// </summary>
public static class CharacterAnimationSetup
{
    public const string SourceFbx = "Assets/Models/Characters/char_guest_traveler.fbx";
    public const string ControllerPath = "Assets/Resources/CharacterLocomotion.controller";
    public const string ControllerResourceName = "CharacterLocomotion";

    /// <summary>动作名（= take 名 = 状态名，顺序就是 Action 参数值 0..11，必须与 CharacterAction 枚举一致）。</summary>
    public static readonly string[] ActionNames =
    {
        "Idle", "Walk", "Climb", "Carry", "Serve", "Cook", "Sit", "SitEat",
        "PourTea", "PourWater", "Bow", "Wipe"
    };

    private const string AnimFolder = "Assets/Animations";

    [MenuItem("Tools/客栈/重建人物骨骼动画")]
    public static void Rebuild()
    {
        ReimportModels();

        if (!AssetDatabase.IsValidFolder(AnimFolder))
        {
            AssetDatabase.CreateFolder("Assets", "Animations");
        }

        List<AnimationClip> clips = new List<AnimationClip>();
        for (int i = 0; i < ActionNames.Length; i++)
        {
            string name = ActionNames[i];
            AnimationClip source = FindClip(name);
            if (source == null)
            {
                Debug.LogWarning($"[CharacterAnimationSetup] {SourceFbx} 里没找到 {name} 动画，跳过（先跑 Tools/blender/build_character_models.py）");
                return;
            }

            AnimationClip copy = CopyClip(source, ClipPath(name), "Character" + name);
            if (copy == null)
            {
                return;
            }

            clips.Add(copy);
        }

        if (File.Exists(ControllerPath))
        {
            AssetDatabase.DeleteAsset(ControllerPath);
        }

        AnimatorController controller = AnimatorController.CreateAnimatorControllerAtPath(ControllerPath);
        controller.AddParameter("Action", AnimatorControllerParameterType.Int);
        controller.AddParameter("Speed", AnimatorControllerParameterType.Float);

        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        AnimatorState[] states = new AnimatorState[ActionNames.Length];
        for (int i = 0; i < ActionNames.Length; i++)
        {
            AnimatorState state = machine.AddState(ActionNames[i]);
            state.motion = clips[i];
            if (ActionNames[i] == "Walk" || ActionNames[i] == "Carry")
            {
                state.speedParameterActive = true;
                state.speedParameter = "Speed";
            }

            states[i] = state;
        }

        machine.defaultState = states[0];

        // AnyState → 每个动作：Action == 枚举值 就切；canTransitionToSelf=false 防止每帧重进当前状态把自己打断
        for (int i = 0; i < ActionNames.Length; i++)
        {
            AnimatorStateTransition transition = machine.AddAnyStateTransition(states[i]);
            transition.hasExitTime = false;
            transition.canTransitionToSelf = false;
            transition.duration = 0.14f;
            transition.AddCondition(AnimatorConditionMode.Equals, i, "Action");
        }

        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        Debug.Log($"[CharacterAnimationSetup] 已重建人物动画：{ActionNames.Length} 个动作（{string.Join("/", ActionNames)}），controller={ControllerPath}");
    }

    /// <summary>
    /// 缺件才建：全部 clip + controller 都在、且没有人物 FBX 比动画资产更新时就什么都不做（重复刷新不重写盘）；
    /// Blender 重新导出过模型（mtime 更新）时按新 FBX 重建一遍。
    /// </summary>
    public static void Ensure()
    {
        bool ok = File.Exists(ControllerPath)
            && AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(ControllerPath) != null
            && !ModelsNewerThanAnimations();
        if (ok)
        {
            for (int i = 0; i < ActionNames.Length; i++)
            {
                if (!File.Exists(ClipPath(ActionNames[i]))
                    || AssetDatabase.LoadAssetAtPath<AnimationClip>(ClipPath(ActionNames[i])) == null)
                {
                    ok = false;
                    break;
                }
            }
        }

        if (!ok)
        {
            Rebuild();
        }
    }

    public static string ClipPath(string actionName)
    {
        return AnimFolder + "/Character" + actionName + ".anim";
    }

    private const string ModelFolder = "Assets/Models/Characters";

    private static bool ModelsNewerThanAnimations()
    {
        DateTime built = File.GetLastWriteTimeUtc(ControllerPath);
        if (!Directory.Exists(ModelFolder))
        {
            return false;
        }

        string[] files = Directory.GetFiles(ModelFolder, "*.fbx");
        for (int i = 0; i < files.Length; i++)
        {
            if (File.GetLastWriteTimeUtc(files[i]) > built)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>强制按最新导入设置重导 14 件人物 FBX（改过 postprocessor / Blender 重导出后用）。</summary>
    private static void ReimportModels()
    {
        if (!Directory.Exists(ModelFolder))
        {
            return;
        }

        string[] files = Directory.GetFiles(ModelFolder, "*.fbx");
        for (int i = 0; i < files.Length; i++)
        {
            string assetPath = files[i].Replace('\\', '/');
            AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);
        }
    }

    private static AnimationClip FindClip(string name)
    {
        UnityEngine.Object[] assets = AssetDatabase.LoadAllAssetsAtPath(SourceFbx);
        for (int i = 0; i < assets.Length; i++)
        {
            AnimationClip clip = assets[i] as AnimationClip;
            if (clip != null && string.Equals(clip.name, name, StringComparison.OrdinalIgnoreCase))
            {
                return clip;
            }
        }

        return null;
    }

    private static AnimationClip CopyClip(AnimationClip source, string path, string name)
    {
        if (File.Exists(path))
        {
            AssetDatabase.DeleteAsset(path);
        }

        // FBX 内嵌 clip 不能直接 Instantiate/CopySerialized 成 AnimationClip 资产（会得到 PreviewAnimationClip），
        // 逐条把曲线按原绑定路径抄进新建的 AnimationClip。
        AnimationClip copy = new AnimationClip();
        copy.name = name;
        copy.legacy = false;
        copy.frameRate = source.frameRate;
        copy.wrapMode = WrapMode.Loop;

        // 循环标记在 clip settings 里（曲线复制不会带过来）；不设的话播到时长末尾就停住不循环
        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(source);
        settings.loopTime = true;
        settings.loopBlend = false;
        AnimationUtility.SetAnimationClipSettings(copy, settings);

        EditorCurveBinding[] curveBindings = AnimationUtility.GetCurveBindings(source);
        for (int i = 0; i < curveBindings.Length; i++)
        {
            EditorCurveBinding binding = curveBindings[i];
            AnimationCurve curve = AnimationUtility.GetEditorCurve(source, binding);
            if (curve != null)
            {
                AnimationUtility.SetEditorCurve(copy, binding, curve);
            }
        }

        EditorCurveBinding[] refBindings = AnimationUtility.GetObjectReferenceCurveBindings(source);
        for (int i = 0; i < refBindings.Length; i++)
        {
            EditorCurveBinding binding = refBindings[i];
            ObjectReferenceKeyframe[] frames = AnimationUtility.GetObjectReferenceCurve(source, binding);
            if (frames != null)
            {
                AnimationUtility.SetObjectReferenceCurve(copy, binding, frames);
            }
        }

        AssetDatabase.CreateAsset(copy, path);
        return AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
    }
}
