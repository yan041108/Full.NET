{{/* 仅内部定义中声明只读账号的观测器挂载令牌，普通后端保持禁用。 */}}
{{- define "fullnet.monitor.deployment" -}}
{{- $resources := default (dict "requests" (dict "cpu" "100m" "memory" "128Mi") "limits" (dict "cpu" "1" "memory" "1Gi")) .resources -}}
{{- $container := dict "name" (default .name .containerName) "image" .image "args" .args "ports" .ports "volumeMounts" .mounts "resources" $resources "securityContext" (dict "allowPrivilegeEscalation" false "readOnlyRootFilesystem" true "capabilities" (dict "drop" (list "ALL"))) -}}
{{- $path := "/-/ready" -}}{{- $port := 9090 -}}
{{- if eq .name "alertmanager" -}}{{- $port = 9093 -}}{{- end -}}
{{- if eq .name "telemetry-collector" -}}{{- $port = 13133 -}}{{- $path = "/" -}}{{- end -}}
{{- if .readerAccount -}}{{- $port = 8080 -}}{{- $path = "/metrics" -}}{{- end -}}
{{- $probe := dict "httpGet" (dict "path" $path "port" $port) -}}
{{- if .tcpProbePort -}}{{- $probe = dict "tcpSocket" (dict "port" .tcpProbePort) -}}{{- end -}}
{{- $_ := set $container "startupProbe" (merge (dict "periodSeconds" 5 "timeoutSeconds" 3 "failureThreshold" 24) $probe) -}}
{{- $_ := set $container "readinessProbe" (merge (dict "periodSeconds" 10 "timeoutSeconds" 3 "failureThreshold" 3) $probe) -}}
{{- if .command -}}{{- $_ := set $container "command" .command -}}{{- end -}}
{{- $labels := default (dict "app.kubernetes.io/part-of" "fullnet-observability" "app.kubernetes.io/name" .name) .labels -}}
{{- $pod := dict "automountServiceAccountToken" false "securityContext" (dict "runAsNonRoot" true "runAsUser" .uid "runAsGroup" .uid "fsGroup" .uid "seccompProfile" (dict "type" "RuntimeDefault")) "containers" (list $container) "volumes" .volumes -}}
{{- $_ := set $pod "nodeSelector" (dict "kubernetes.io/os" "linux") -}}
{{- if .readerAccount -}}
{{- $_ := set $pod "serviceAccountName" .readerAccount -}}
{{- $_ := set $pod "automountServiceAccountToken" true -}}
{{- end -}}
{{- toJson (dict "apiVersion" "apps/v1" "kind" "Deployment" "metadata" (dict "name" .name "namespace" .namespace "labels" $labels) "spec" (dict "replicas" 1 "strategy" (dict "type" "Recreate") "selector" (dict "matchLabels" $labels) "template" (dict "metadata" (dict "labels" $labels "annotations" (dict "fullnet.io/config-sha256" .checksum)) "spec" $pod))) -}}
{{- end -}}
