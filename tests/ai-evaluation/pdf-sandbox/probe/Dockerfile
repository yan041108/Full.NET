# 与正式解析器相同的固定运行时；对抗探针不随正式镜像发布。
FROM mcr.microsoft.com/dotnet/runtime-deps@sha256:cf54343bc41fbd4e0d4d9857b820ca5740761a122f1980403205691f13cbadbe
WORKDIR /app
COPY --chmod=0555 Full.NET.PdfSandbox.Probe /app/parser
USER 65532:65532
ENTRYPOINT ["/usr/bin/timeout", "--signal=KILL", "--kill-after=1", "30", "/app/parser"]
