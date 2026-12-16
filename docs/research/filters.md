# 24 槽滤镜 · 为什么两份同样大的 BIN 使用不同版本

[研究索引](README.md) · [滤镜导入故障](README.md#ft-01--读完文件后滤镜去了哪里) · [English summary](#english-summary)

**只把一款滤镜从 F12 拖到 F13，文件长度不变，格式版本却会变化。** 0.8.2 的 Windows 编辑器按最高使用槽位判断格式，按非空槽数量计算长度。把排序后的卡片序号当成机身槽号，会悄悄改掉用户的布局。

## FT-02 · 先做稀疏槽位测试

| 实际使用槽 | 记录数 | 格式 | 字节数 | 槽位掩码 |
| --- | ---: | --- | ---: | --- |
| F12 | 1 | R5CUST4 | 2,580 | 0x000800 |
| F13 | 1 | R5CUST5 | 2,580 | 0x001000 |
| F01、F24 | 2 | R5CUST5 | 5,032 | 0x800001 |
| F01 至 F24 | 24 | R5CUST5 | 58,976 | 0xffffff |

[Filters.cs](../../App/Filters.cs) 的 `Encode` 和 `Unpack` 是本版依据。头部 128 字节，每个已用槽占 2,452 字节，依次包括 4 字节槽号、24 字节短名、64 字节名称和 1,180 个小端 16 位数。槽号从 1 开始，掩码位从 0 开始。名称限制按 UTF-8 **字节**计。

只用 Python 标准库即可复算。示例不生成文件。

```python
for slots in ([12], [13], [1, 24], range(1, 25)):
    version = 5 if max(slots) > 12 else 4
    mask = sum(1 << (i - 1) for i in slots)
    print(version, 128 + len(slots) * 2452, f"{mask:06x}")
# 4 2580 000800
# 5 2580 001000
# 5 5032 800001
# 5 58976 ffffff
```

## FT-03 · 排序、导入和机身显示分别验收

| 操作 | 最该观察的结果 |
| --- | --- |
| 筛选一个品牌，再取消筛选 | 查看库的排序不应改变已编排的机内槽。主动整理槽位后另记新顺序 |
| F01 与 F24 交换、插入、撤销 | 逐槽比较配方身份和空位。只核记录总数会错过顺序变化 |
| 同一配方出现两次 | 本版导出禁止重复配方。读取旧文件时可容忍相同配方占不同槽，重复槽号仍拒绝 |
| 导入库外配方 | 读取器按完整记录匹配内置库，再重新编码比对。未知配方不能仅凭名称认领，拒绝也无法单独说明文件损坏 |
| 小图标更新，大菜单仍是旧字形 | 分开检查拍摄页、菜单、选中态和两套资源。机主在 4.38 就观察到这类错配 |
| 文件读完但槽位为零 | 转到 [FT-01](README.md#ft-01--读完文件后滤镜去了哪里)，区分读卡、保存目录及机内提交 |

还有一处容易漏掉的交叉影响。滤镜和画幅共用菜单入口。[features.py 的 application](../../core/r5core/features.py) 专门处理仅开画幅和仅开滤镜时的不同去向。回归至少比较全关、仅画幅、仅滤镜和两项都开。只看全开版会漏掉关闭其中一项后的问题。

资源的体积和内容也要分别看。4.38 缓存复核时，两套 UXC 相对 4.33 分别增加 116,228 和 116,124 字节。逐项比较两套回放尺寸图标，18 项的键、标志、尺寸及压缩图像流都保留。这个结论只覆盖回放尺寸图标，不能外推到 F01–F24 的菜单大图。参见[画稿与资源说明](../../core/MAINTAINERS.md)。

当前 168 份预设的来源和两个实验近似配方见[第三方材料](../../THIRD_PARTY.md)。预设库规模与相机可用槽位数互相独立。

## English summary

A single preset in F12 and a single preset in F13 occupy the same number of bytes but select different format versions. Test sparse slots, duplicate handling and byte-for-byte round trips. Check the live-view icon and large menu art separately. A successful read does not establish that the camera committed its internal library.
