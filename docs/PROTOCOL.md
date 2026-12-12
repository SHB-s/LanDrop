# 协议说明

电脑端是服务端，手机端是客户端，全部走局域网。协议故意做得很小，方便用 `curl` 调试，也方便用浏览器直接访问。

## 端口

| 端口 | 协议 | 用途 |
| --- | --- | --- |
| 8848 | TCP | HTTP 传输与页面 |
| 8849 | UDP | 自动发现（电脑广播 + 应答询问） |

两个端口都可以在电脑端改（发现端口固定为 8849）。

## 自动发现

**电脑 → 广播**（每 2.5 秒，目标是 `255.255.255.255:8849` 以及每个网卡的子网广播地址）：

```json
{"app":"LanDrop","type":"announce","version":"1.0.1","name":"书房电脑",
 "platform":"windows","port":8848,"auth":false}
```

**手机 → 询问**（可选，用于立即触发应答）。报文是纯文本，非 JSON：

```
LANDROP_DISCOVER_V1
```

电脑收到后回一条与上面同格式的 JSON。手机端以 **UDP 包的源地址** 作为电脑 IP、以 JSON 里的 `port` 作为端口，因此多网卡/热点的场景也能用。

## 认证

电脑端可以设置访问码（默认关闭）。开启后所有请求都需要携带：

- 请求头 `X-Auth: 1234`
- 或查询参数 `?key=1234`

校验失败返回 `403`。网页版会把访问码嵌进页面里的 JS，所以用浏览器打开 `http://ip:8848/?key=1234` 也能正常操作。

## 接口

所有接口都返回 UTF-8 JSON；错误统一为：

```json
{"error":"人类可读的错误原因"}
```

| 方法 | 路径 | 说明 |
| --- | --- | --- |
| GET | `/` | 内置网页版 |
| GET | `/api/info` | 电脑名、共享目录、端口、是否需要访问码 |
| GET | `/api/list?path=` | 列出目录，`path` 为相对共享目录的路径，空表示根 |
| GET | `/api/download?path=` | 下载文件，支持 `Range: bytes=0-` |
| POST | `/api/upload?path=&name=` | 上传，请求体是文件原始字节 |
| POST | `/api/mkdir?path=&name=` | 新建文件夹 |
| POST | `/api/delete?path=` | 删除文件或文件夹（递归，不可恢复） |
| GET | `/api/zip?path=` | 把文件夹打包成 zip 下载 |

### `GET /api/info`

```json
{"app":"LanDrop","version":"1.0.1","name":"书房电脑","platform":"windows",
 "port":8848,"auth":false,"root":"D:\\Share","free":631696195584}
```

### `GET /api/list`

```json
{"path":"照片","parent":"","entries":[
  {"name":"IMG_0001.jpg","dir":false,"size":204800,"mtime":1765538760000},
  {"name":"2026","dir":true,"size":0,"mtime":1765538700000}
]}
```

`mtime` 是毫秒级 Unix 时间戳。目录排在文件前面，按名称不区分大小写排序。

### `POST /api/upload`

```bash
curl -X POST -H "Content-Type: application/octet-stream" \
     --data-binary @photo.jpg \
     "http://192.168.1.5:8848/api/upload?path=&name=photo.jpg"
```

- 必须带 `Content-Length`（`411` 表示缺失），长度可以是 0（空文件）。
- 请求体就是文件内容，边收边写盘，不占内存。
- 同名文件自动改名为 `photo (1).jpg`，返回实际保存的名字：

```json
{"ok":true,"name":"photo (1).jpg","size":204800}
```

### `GET /api/download`

响应头包含 `Content-Disposition`（ASCII 回退名 + RFC 5987 的 `filename*`）和 `Accept-Ranges: bytes`。带 `Range` 时返回 `206` 与 `Content-Range`。

### `GET /api/zip`

把指定文件夹压缩到临时目录后流式返回，结束后删除临时文件。压缩包内保留相对路径。

## 安全边界

- `path` 参数一律经 `Path.GetFullPath` 校验，必须落在共享目录内，`..` 越界返回 `403`。
- 只监听局域网，不做任何内网穿透或端口映射。
- 没有 TLS：同一网段的其他人可以抓包看到内容，敏感文件请先提高信任门槛（设置访问码 / 换独立网络）。

## 调试小抄

```bash
curl http://192.168.1.5:8848/api/info
curl "http://192.168.1.5:8848/api/list?path="
curl -O -J "http://192.168.1.5:8848/api/download?path=photo.jpg"
curl -X POST "http://192.168.1.5:8848/api/mkdir?path=&name=新文件夹"
```