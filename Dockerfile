# syntax=docker/dockerfile:1

# 1. 构建 Vue 前端，产物输出到 backend/DocSystem/wwwroot
FROM node:22-alpine AS frontend
WORKDIR /src/frontend
COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci
COPY frontend/ ./
RUN npm run build

# 2. 还原并发布 .NET 8 后端，包含上一步生成的前端静态文件
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS backend
WORKDIR /src/backend/DocSystem
COPY backend/DocSystem/DocSystem.csproj ./
RUN dotnet restore
COPY backend/DocSystem/ ./
COPY --from=frontend /src/backend/DocSystem/wwwroot ./wwwroot
RUN dotnet publish -c Release -o /app/publish --no-restore

# 3. 运行时镜像：数据挂载到 /data，监听 8080
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=backend /app/publish .
ENV ASPNETCORE_URLS=http://+:8080 \
    DATA_DIR=/data
VOLUME /data
EXPOSE 8080
ENTRYPOINT ["dotnet", "DocSystem.dll"]
