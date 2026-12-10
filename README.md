# 云笺 · 个人在线文档系统

一个基于 .NET 8 与 Vue 3 的单体个人文档系统：纯文件系统存储，无数据库依赖；支持多级目录、Markdown 编辑、图片上传、用户与权限管理，并内置并发控制与会话即时吊销机制。

## 技术栈

- **后端**：.NET 8 ASP.NET Core Minimal API、JWT、IMemoryCache、BackgroundService
- **前端**：Vue 3（Composition API）、Vite、Element Plus、md-editor-v3、Axios、Vue Router
- **存储**：本地 JSON 索引 + Markdown 文件 + 图片文件，无数据库
- **部署**：.NET 单体托管前端静态产物，或 Docker 容器部署

## 核心功能

- 首次启动初始化唯一管理员，未初始化时业务接口返回 `428`
- 管理员创建/启停/删除普通用户、重置密码（强制旧会话下线）
- 多级目录树：新建、重命名、拖拽移动（防循环引用）、递归删除
- Markdown 文档：默认仅预览，可切换编辑；1.5 秒防抖自动保存与 `Ctrl+S` 保存
- 多标签页版本冲突检测：返回 `409`，提供「加载最新内容」与「强制覆盖保存」
- 图片上传：5MB 限制、Magic Bytes 格式校验、按用户隔离鉴权访问
- 移动端适配：目录抽屉、响应式布局、弹窗自适应
- 后台任务：每 24 小时清理孤儿文档（超过 24 小时）与无引用图片（超过 7 天）

## 目录结构

```text
.
├── Dockerfile                  # 多阶段镜像构建
├── docker-compose.yml          # 容器运行配置（当前使用本地镜像）
├── .dockerignore
├── 开发文档.md                  # 原始技术开发说明书
├── backend/
│   └── DocSystem/
│       ├── Program.cs          # 服务装配、中间件、静态托管
│       ├── appsettings.json
│       ├── Models/             # 数据契约
│       ├── Endpoints/          # 系统/认证/账号/目录/文档/资源 API
│       ├── Services/           # 原子存储、账号与索引、鉴权、清理任务
│       └── wwwroot/            # 前端构建产物（由 Vite 生成）
└── frontend/
    ├── package.json
    ├── vite.config.js          # /api 代理；构建输出到后端 wwwroot
    ├── index.html
    └── src/
        ├── api/                # Axios 封装、Token/CSRF、状态缓存
        ├── router/             # 路由守卫
        ├── store/              # 登录状态
        ├── views/              # 初始化、登录、工作台、用户管理
        ├── components/         # Markdown 编辑器
        ├── App.vue
        └── styles.css
```

## 本地运行

环境要求：.NET SDK 8、Node.js 22。

```bash
# 后端（launchSettings 默认 DATA_DIR=data，监听 5080）
cd backend/DocSystem
dotnet restore
dotnet run

# 前端开发服务器（代理 /api 到 5080）
cd frontend
npm install
npm run dev
```

浏览器打开 `http://localhost:5173`（开发模式）或 `http://localhost:5080`（直接访问后端托管页面）。首次访问会进入 `/init`，创建唯一管理员账号。

生成生产前端产物：

```bash
cd frontend
npm run build
```

产物输出到 `backend/DocSystem/wwwroot/`，随后由 .NET 直接托管。

## Docker 运行

`Dockerfile` 分三阶段构建：Node 构建前端 → .NET SDK 发布后端 → ASP.NET 运行时托管。容器监听 `8080`，数据目录为 `/data`。

当前 `docker-compose.yml` 使用本地镜像 `docsystem:local`（`pull_policy: never`），因此需先构建镜像：

```bash
cd e:/code/document
docker build -t docsystem:local .
docker compose up -d
```

按当前 compose 配置，访问地址为 `http://localhost:18888`；宿主机数据目录为 `/vol1/1000/docker/docsystem/data`，挂载到容器 `/data`。在其他机器上使用时请按实际情况修改该路径。

> 生产环境请在 `docker-compose.yml` 的 `environment` 中注入 `JWT_SECRET`（当前文件未配置该变量），否则后端会使用 `appsettings.json` 中的开发默认值。

## 配置项

| 变量 | 说明 |
| :--- | :--- |
| `DATA_DIR` | 数据根目录；本地默认应用基目录下的 `data`，Docker 中为 `/data` |
| `JWT_SECRET` | JWT 签名密钥，生产环境必须替换为至少 32 位随机字符串 |
| `RESET_ADMIN_PASSWORD` | 启动时重置管理员密码并递增 `tokenVersion`，用于死锁兜底 |
| `ASPNETCORE_URLS` | 监听地址，Docker 中为 `http://+:8080` |

## 数据存储结构

```text
/data
├── accounts.json                  # 全局账号索引与权限配置
└── users/
    └── {user_uuid}/
        ├── index.json             # 目录树与文档元数据索引
        ├── docs/{doc_uuid}.md     # 扁平化 Markdown 文件
        └── assets/{img_uuid}.{ext}# 图片文件
```

所有 JSON 与文档写入采用「临时文件 → FlushToDisk → 原子替换」协议；`accounts.json` 使用全局锁，每个用户使用独立锁，避免文件撕裂与跨用户阻塞。

## API 概览

| 模块 | 路径 | 权限 | 说明 |
| :--- | :--- | :--- | :--- |
| 系统 | `GET /api/system/status` | 匿名 | 返回 `initialized` |
| 系统 | `POST /api/system/init` | 匿名 | 创建唯一管理员，之后永久禁止 |
| 认证 | `POST /api/auth/login` | 匿名 | 返回 Token 与用户信息，写入 HttpOnly Cookie |
| 认证 | `POST /api/auth/logout` | 匿名 | 清除 Cookie |
| 账号 | `GET/POST /api/admin/users` | Admin | 列表 / 创建普通用户 |
| 账号 | `PUT /api/admin/users/{id}/status` | Admin | 启用/禁用账号 |
| 账号 | `PUT /api/admin/users/{id}/password` | Admin | 重置密码 |
| 账号 | `DELETE /api/admin/users/{id}` | Admin | 删除普通账号及其数据目录 |
| 目录 | `GET /api/tree` | 登录 | 返回 `revision` 与节点列表 |
| 目录 | `POST /api/nodes` | 登录 | 新建目录或文档 |
| 目录 | `PATCH/DELETE /api/nodes/{id}` | 登录 | 重命名/移动/删除节点 |
| 文档 | `GET/PUT /api/docs/{id}` | 登录 | 读取/保存，`PUT` 携带 `expectedDocVersion` |
| 加密 | `GET /api/crypto/public-key` | 匿名 | 返回服务端 RSA 公钥（公钥可公开） |
| 加密 | `POST /api/crypto/session` | 匿名 | RSA-OAEP 协商 AES-GCM 会话密钥 |
| 资源 | `POST /api/assets/upload` | 登录 | 加密 JSON 提交图片字节，返回 `/api/assets/{fileName}` |
| 资源 | `GET /api/assets/{fileName}` | 登录 | 以加密 JSON 返回图片字节，前端解密后生成 Blob URL |

## 安全设计

- JWT Claims 包含 `sub`、`role`、`tv`（tokenVersion）。每次请求核对账号状态与会话版本；禁用账号或重置密码后旧会话立即失效。
- 除系统状态、初始化、登录、加密协商外，所有 API 均要求认证；写请求额外校验 CSRF Token。
- 应用层数据加密：前端通过 RSA-OAEP（SHA-256）把随机 AES-256 会话密钥加密后提交给后端，后端私钥解密并缓存在内存；之后所有 `/api` 请求体与响应体均使用 AES-GCM 加密封装为 `{"payload": "..."}`。登录密码、文档内容、用户资料、图片字节、错误信息都不以明文传输；缺少会话或提交明文请求体会被拒绝（460/400）。协议层错误（460/400、会话协商失败）因无可用会话密钥，只返回状态码与响应头、响应体为空；业务错误仍经同一会话密钥加密后返回。
- 服务端 RSA 私钥持久化在数据目录 `crypto.pem`，公钥接口仅返回公钥；服务重启后会话缓存失效，前端自动重新协商并重试原请求。
- 图片上传按 Magic Bytes 校验格式，文件名强校验为 `^[a-f0-9]{32}\.(jpg|png|gif|webp)$`，仅从当前用户目录读取，杜绝路径穿越与跨账号嗅探；图片响应同样是密文，前端解密后用 Blob URL 渲染，文档仍保存原始资源路径。
- 说明：JWT/Cookie、CSRF Token、会话 ID、URL 路径与查询参数属于协议元数据，仍以明文出现在 HTTP 头/URL 中；生产环境仍应启用 HTTPS 保护这些元数据。应用层加密保护的是请求体与响应体中的业务数据。
- 创建文档先写 `.md` 再更新索引，失败时回滚；删除文档先更新索引再删物理文件，避免出现「幽灵索引」。

## 验证记录

- `dotnet build` 与 `npm run build` 均通过。
- 端到端接口验证 30/30 通过，覆盖初始化门禁、登录、版本冲突、防循环移动、图片鉴权、CSRF、会话吊销等。
- 加密协议跨语言验证 68/68 通过：RSA-OAEP 协商、AES-GCM 请求/响应密文、401/409 错误加密、图片密文上传/下载、缺少会话与明文请求体拒绝、会话重新协商恢复，以及协商失败与协议错误响应为空体且全程无明文诊断串。
- 浏览器验证覆盖登录、文档自动保存、预览/编辑切换、图片 Blob 渲染、服务重启后会话自动重建，以及 390×844 手机视口下的布局与弹窗。
