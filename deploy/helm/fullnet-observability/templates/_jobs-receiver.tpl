{{- define "fullnet.monitor.jobsReceiver" -}}
{{- $name := "jobs-alert-receiver" -}}
{{- $config := .config -}}
{{- $source := $config.source -}}
{{- if not (trim $source) -}}{{- fail "jobsReceiver.source is required" -}}{{- end -}}
{{- $image := required "jobsReceiver.image is required" $config.image -}}
{{- $claim := required "jobsReceiver.claim is required" $config.claim -}}
{{- $server := required "jobsReceiver.serverSecretName is required" $config.serverSecretName -}}
{{- $client := required "jobsReceiver.clientSecretName is required" $config.clientSecretName -}}
{{- if eq $server $client -}}{{- fail "jobsReceiver requires separate server and client Secrets" -}}{{- end -}}
{{- $metadata := dict "name" $name "namespace" .namespace -}}
{{/* 独立标签把接收器排除在监控平台的通用入口许可之外，避免策略许可并集放开流量。 */}}
{{- $labels := dict "app.kubernetes.io/name" $name -}}
{{- $volumes := list
  (dict "name" "config" "configMap" (dict "name" $name))
  (dict "name" "tls" "secret" (dict "secretName" $server "defaultMode" 288 "items" (list
    (dict "key" "tls.key" "path" "tls.key") (dict "key" "tls.crt" "path" "tls.crt") (dict "key" "token" "path" "token"))))
  (dict "name" "receipts" "persistentVolumeClaim" (dict "claimName" $claim)) -}}
{{- $mounts := list
  (dict "name" "config" "mountPath" "/app" "readOnly" true)
  (dict "name" "tls" "mountPath" "/run/jobs-alerts" "readOnly" true)
  (dict "name" "receipts" "mountPath" "/var/lib/jobs-alerts") -}}
{{/* 接收器在验证证书并打开回执文件后才监听端口，不增加匿名 HTTP 探针。 */}}
{{- $resources := dict "requests" (dict "cpu" "20m" "memory" "32Mi") "limits" (dict "cpu" "250m" "memory" "128Mi") -}}
{{/* 既有 Deployment 按容器名合并，回执文件按 UID 限制为所有者可读写。 */}}
{{- $deployment := include "fullnet.monitor.deployment" (dict "name" $name "namespace" .namespace "image" $image
  "labels" $labels "uid" 65534 "containerName" "receiver" "command" (list "node" "/app/receiver.mjs")
  "args" (list) "resources" $resources
  "ports" (list (dict "name" "https" "containerPort" 8443)) "tcpProbePort" "https"
  "checksum" (sha256sum $source) "volumes" $volumes "mounts" $mounts) | fromJson -}}
{{- $alertmanager := dict "podSelector" (dict "matchLabels" (dict "app.kubernetes.io/name" "alertmanager" "app.kubernetes.io/part-of" "fullnet-observability")) -}}
{{- $policy := dict "podSelector" (dict "matchLabels" $labels) "policyTypes" (list "Ingress" "Egress")
  "ingress" (list (dict "from" (list $alertmanager) "ports" (list (dict "protocol" "TCP" "port" 8443)))) "egress" (list) -}}
{{- toJson (list
  (dict "apiVersion" "v1" "kind" "ConfigMap" "metadata" $metadata "data" (dict "receiver.mjs" $source))
  $deployment
  (dict "apiVersion" "v1" "kind" "Service" "metadata" $metadata "spec" (dict "type" "ClusterIP" "selector" $labels
    "ports" (list (dict "name" "https" "port" 8443 "targetPort" "https"))))
  (dict "apiVersion" "networking.k8s.io/v1" "kind" "NetworkPolicy" "metadata" $metadata "spec" $policy)) -}}
{{- end -}}
