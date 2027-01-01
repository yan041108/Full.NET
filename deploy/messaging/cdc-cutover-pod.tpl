{{/* 仅由离线生成器加载。沿用常驻 API 的安全上下文、挂载、配置引用和探针。 */}}
{{- include "fullnet.validate" . -}}
{{- if or (not .Values.roles.api) .Values.roles.worker .Values.roles.migrator -}}
  {{- fail "CDC window requires an API-only release" -}}
{{- end -}}
{{- if or (not .Values.networkPolicy.enabled) .Values.logging.localFile.enabled -}}
  {{- fail "CDC window requires NetworkPolicy and cannot share a local log volume" -}}
{{- end -}}
{{- if not .Values.image.digests.api -}}
  {{- fail "CDC window requires image.digests.api" -}}
{{- end -}}
{{- if not (or .Values.runtime.configMapName .Values.runtime.secretName) -}}
  {{- fail "CDC window requires external runtime configuration for Kafka and Connect" -}}
{{- end -}}
{{/* 保留常驻 API 的所有伸缩名额，临时实例额外计入连接与入口预算。 */}}
{{- $apiCount := max .Values.api.hpa.maxReplicas .Values.api.replicaCount -}}
{{- $workerCount := max .Values.worker.hpa.maxReplicas .Values.worker.replicaCount -}}
{{- $budget := .Values.databaseConnectionBudget -}}
{{- $needed := add (mul (add $apiCount 1) $budget.apiMaxPoolSize) (mul $workerCount $budget.workerMaxPoolSize) $budget.migrationReserve -}}
{{- if gt $needed (int64 $budget.total) -}}
  {{- fail (printf "CDC window database connection budget requires %d" $needed) -}}
{{- end -}}
{{- if and .Values.production (gt (mul (add $apiCount 1) .Values.applicationRateLimiting.globalApiPermitLimitPerMinutePerReplica) (mul 60 .Values.edgeProtection.globalRateLimitPerSecond)) -}}
  {{- fail "CDC window exceeds edge global rate budget" -}}
{{- end -}}
{{- $deployment := include (print $.Template.BasePath "/api-deployment.yaml") . | fromYaml -}}
{{- $pod := $deployment.spec.template -}}
{{- $container := first $pod.spec.containers -}}
{{- $switches := 0 -}}
{{- range $env := $container.env -}}
  {{- if eq $env.name "Messaging__DeliveryCutover__Enabled" -}}
    {{- if or (ne $env.value "false") (hasKey $env "valueFrom") -}}{{ fail "expected closed API cutover gate" }}{{- end -}}
    {{- $_ := set $env "value" "true" -}}
    {{- $switches = add1 $switches -}}
  {{- end -}}
{{- end -}}
{{- if ne $switches 1 -}}{{ fail "expected exactly one API cutover gate" }}{{- end -}}
{{/* 固定名称避免同一 Release 重复创建。区别于业务 Service 和 ReplicaSet，保留原网络策略的实例标签。 */}}
{{- $_ := set $pod.metadata "name" (printf "%s-cdc-cutover" (include "fullnet.fullname" .)) -}}
{{- $_ := set $pod.metadata "namespace" .Release.Namespace -}}
{{- $_ := set $pod.metadata.labels "app.kubernetes.io/component" "cdc-cutover" -}}
{{- $service := include (print $.Template.BasePath "/api-service.yaml") . | fromYaml -}}
{{- if or (ne (get $service.spec.selector "app.kubernetes.io/component") "api") (ne (get $deployment.spec.selector.matchLabels "app.kubernetes.io/component") "api") -}}
  {{- fail "CDC window must be excluded from API Service and Deployment selectors" -}}
{{- end -}}
{{- $_ := unset $pod.spec "topologySpreadConstraints" -}}
{{- $_ := set $pod.spec "restartPolicy" "Never" -}}
{{- $_ := set $pod.spec "activeDeadlineSeconds" 300 -}}
{{- $_ := set $pod.spec "automountServiceAccountToken" false -}}
{{- $_ := set $pod "kind" "Pod" -}}
{{- $_ := set $pod "apiVersion" "v1" -}}
{{- mustToJson $pod -}}
