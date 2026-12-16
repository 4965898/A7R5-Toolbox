# FL2 / FL3 · 拍摄页一直显示 ST，该查图标还是参数？

[研究索引](README.md) · [24 槽滤镜](filters.md) · [English summary](#english-summary)

4.31 的现场问题是拍摄页总显示 ST，旁边还有星号。最有用的实验是在同一份 AP 程序上固定主选择，只改变界面快照中的基础外观。**发送端仍然给出 FL2，状态栏却可以在 ST 和 FL2 之间切换。**

## FL-01 · 同一选择有三套编号

下表来自 4.31 AP 指令回放。发送值取自序列化缓冲区，显示值取自状态栏选择逻辑。这里没有读取当时机身的实时属性，也没有验证照片的实际色彩。

| 菜单主选择 | 快照中的基础外观 | 发送编号 | 状态栏 |
| --- | ---: | ---: | --- |
| 17（FL2） | 0 | 19 | ST |
| 17（FL2） | 10 | 19 | FL2 |
| 18（FL3） | 0 | 20 | ST |
| 18（FL3） | 11 | 20 | FL3 |
| 5（普通 FL） | 0 | 0 | ST |
| 5（普通 FL） | 5 | 15 | FL |

FL2、FL3 在这版有专门的发送映射。普通 FL 在同一对照中连发送值也随绑定变化。只修两个特殊项的名称，不能推断所有普通外观都能恢复。因此迁移时要分别记录菜单值、持久绑定、界面快照、发送值及其实际消费者。用出厂默认表代替已保存设置会漏掉前两行的差异。

**星号也要单测。** 原图标右上角已有装饰图形，参数被修改时还会单独画一个小星号。先保持八个参数均为默认，随后每次只改一项。历史实验做了 10 组输入，每组 9 种参数状态。独立星号随参数差异变化，不能据它推断当前外观名称。

## FL-02 · 从能选到真的改变颜色

1. 菜单移动光标与确认选择分别记录。在旧版回放中，五个选择在空闲态各到达一次设置入口，在标签浏览态均未提交。到达入口不能证明设置已应用。
2. 如果名称变化而成像疑似没变，固定光源、白平衡、曝光、机内微调和拍摄格式，保留 ST、FL、FL2、FL3 的同场景对照。主 JPEG 与 RAW 内嵌预览单独比较。不要用软件默认显影的 RAW 来判断机内 JPEG 风格。
3. 从自定义槽切回原生外观，再重新进入。若首次选择正常、返回后才错误，记录恢复前后的主选择和绑定。已有素材能正确画出名称时，继续重绘同一套图标很难解释这个差异。

## 源码入口与来源

[模板生成](../../core/r5core/rules.py)按字段定位并更新校验。[colour_fields.json 的来源说明](../../core/r5core/data/rea/README.md)记录了来自 REA 固定快照的 13 组字段。[模块组合](../../core/r5core/features.py)在启用滤镜时处理 12 份地区模板。13 组字段、12 份模板和 24 个自定义槽是三个不同维度，不能互换。

早期跨机型对照参考 [lzh2016zzz/a7cr-fl23-research](https://github.com/lzh2016zzz/a7cr-fl23-research)。R5 的构建和嵌套组件来源见[第三方材料](../../core/THIRD_PARTY.md)。表中编号限于该版实验，不应跨固件硬套。

## English summary

In 4.31 replay, keeping FL2 selected while changing the stored base binding switched the status icon between ST and FL2. The serialized value remained 19. Standard FL behaved differently. Test cursor movement, committed selection, saved binding, status icon, adjustment indicator and rendered photo separately.
