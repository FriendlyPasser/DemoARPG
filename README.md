# DemoARPG

一个基于 Unity 的 ARPG Demo 项目。

## 环境要求

- Unity（版本见 `ProjectSettings/ProjectVersion.txt`）
- Git LFS：克隆前先执行 `git lfs install`

## 获取项目

```bash
git lfs install
git clone https://github.com/FriendlyPasser/DemoARPG.git
```

然后在 Unity Hub 中选择 “Add project from disk” 打开该目录。

## 人物动作 Demo

打开 `Assets/Scenes/Demo.unity` 直接运行。场景由菜单 `DemoARPG/Rebuild Demo Scene`（`Assets/Editor/DemoBuilder.cs`）生成。

| 操作 | 说明 |
| --- | --- |
| 左键 | 移动 / 点击敌人攻击（可按住） |
| Shift + 左键 | 原地攻击 |
| 右键 | 重击 |
| Q | 旋风斩 |
| 空格 | 闪避 |
| 滚轮 | 缩放 |

角色模型与动画来自 Quaternius 的 Universal Base Characters、Modular Character Outfits - Fantasy 和 Universal Animation Library（均为 CC0）。动画片段已提取到 `Assets/Art/Quaternius/Animations`；如需重新提取，把 `UAL1.fbx`、`UAL2.fbx` 放到 `Assets/_Source/` 后执行菜单 DemoARPG > Extract Animation Clips。
