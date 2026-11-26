# 仅消费已验证的 linux-x64 Native AOT 工具，不携带源码、SDK、模型或业务凭据。
FROM mcr.microsoft.com/dotnet/runtime-deps@sha256:cf54343bc41fbd4e0d4d9857b820ca5740761a122f1980403205691f13cbadbe
WORKDIR /app
COPY --chmod=0555 Full.NET.Ai.DocxParser /app/parser
COPY licenses/ /app/licenses/
USER 65532:65532
ENTRYPOINT ["/usr/bin/timeout", "--signal=KILL", "--kill-after=1", "30", "/app/parser"]
