# A 口对焦 · 菜单、镜头能力和实际合焦怎么分开查

[研究索引](README.md) · [English summary](#english-summary)

4.34 时，机主使用 LA-EA5 与适马 12–24，照片半按能把焦点从远处移到近处，视频待机却锁在灰色 MF。后来机主在 4.38 报告 A 口能自动对焦。两次观察没有按相同镜头、模式和录像阶段逐一配对，不能推断所有镜头在 REC 中都能持续跟焦。

## AF-01 · 已经有镜头兼容改动，为什么菜单仍然灰？

早期核对发现，4.34 已包含镜头能力兼容处理。镜头上报、菜单规则和实际驱动分别发生在不同位置。仅重复已有的能力处理，无法解释为何同一组合在拍照和视频待机下表现不同。

研究中先把「使用此镜头时无效」的单行提示与其他提示区分开，随后比较模式规则。目标规则有两个动作，一个把请求改成 MF，另一个禁用菜单项。上游条件还被其他功能读取。因此最终选择只改变这条规则的动作数量，保留其他消费者。当前入口见 [features.py](../../core/r5core/features.py) 中的 `cp_lens` 和 `application`。

| 电影 P、A 口，受控的能力输入 | 请求 | 原规则 | 去掉该规则的两个动作后 |
| --- | --- | --- | --- |
| 反差和相位 AF 均支持 | AF-C | 强制 MF，禁用菜单 | 保留 AF-C，所测禁用原因消失 |
| 两者均支持 | MF | MF | 仍为 MF |
| 反差 AF 不支持 | AF-C | MF | 独立规则仍会强制 MF |

这些是 4.34 AP 基线上的离线结果。历史对照覆盖照片 P 和电影 P、A 和 E 卡口、两项能力各开关、AF-C 和 MF 两种输入，再比较改动前后，共 64 次求值。**64 次规则求值不等于 64 支镜头实测。** 实镜可能还会上报其他限制。

## AF-02 · 用同一镜头区分四种结果

| 记录点 | 有效证据 | 仍回答不了什么 |
| --- | --- | --- |
| 菜单 | AF-C 可选，退出后读回仍为 AF-C | 镜头是否开始移动 |
| 照片半按 | 同机位近远两个细节目标，清晰平面随选择改变 | 视频待机行为 |
| 视频待机 | 记录是否按住 AF-ON、是否触摸，以及焦平面是否移动 | 录像时能否维持 |
| 录制中 | 检查成片中的近 → 远 → 近切换，记录迟滞、丢失与重获 | 其他镜头、帧率或转接环表现 |

21:9 取景研究还提供了一个反例。静照触摸与电影重新指定焦点使用不同的坐标请求。观察到新坐标到达，只能证实目标位置改变。判断合焦要看实际清晰平面。若手动指定和 Auto 都不能识别同一对象，先看 [AI-01](README.md#ai-01--为什么人眼能用仍要检查模型加载) 的共同路径，避免把所有无框现象都归到转接环。

## English summary

A grayed-out movie menu, the requested AF mode, actual focus movement and continuous refocusing in recorded footage are separate observations. The historical replay varied capability flags and mode inputs. A second rule could still force MF. The owner's A-mount success report did not cover every lens or recording mode.
