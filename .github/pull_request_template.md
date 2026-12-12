## 改了什么

<!-- 一句话说明这个 PR 的目的 -->

## 为什么

<!-- 关联的 Issue：Closes #123 -->

## 怎么验证的

- [ ] 电脑端构建通过（`windows/build.ps1`）
- [ ] 手机端构建通过（`gradlew assembleRelease`）
- [ ] 实际连过一次手机/模拟器，传输正常
- [ ] 界面改动已附截图

## 检查项

- [ ] 电脑端仍使用 C# 5 语法（不引入字符串插值、`?.`、`nameof` 等）
- [ ] 手机端没有新增 AndroidX / 第三方依赖
- [ ] 没有提交 `dist/`、`build/`、`local.properties`、日志或个人信息
- [ ] 如涉及协议/行为变化，已更新 `docs/PROTOCOL.md` 与 `CHANGELOG.md`

## 截图（界面改动必填）