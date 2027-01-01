{{/*
Full.NET Helm helpers：命名、校验与安全默认值。
*/}}

{{- define "fullnet.name" -}}
{{- default .Chart.Name .Values.nameOverride | trunc 63 | trimSuffix "-" -}}
{{- end -}}

{{- define "fullnet.fullname" -}}
{{- if .Values.fullnameOverride -}}
{{- .Values.fullnameOverride | trunc 63 | trimSuffix "-" -}}
{{- else -}}
{{- printf "%s-%s" .Release.Name (include "fullnet.name" .) | trunc 63 | trimSuffix "-" -}}
{{- end -}}
{{- end -}}

{{- define "fullnet.labels" -}}
app.kubernetes.io/name: {{ include "fullnet.name" . }}
helm.sh/chart: {{ printf "%s-%s" .Chart.Name .Chart.Version | replace "+" "_" }}
app.kubernetes.io/instance: {{ .Release.Name }}
app.kubernetes.io/managed-by: {{ .Release.Service }}
app.kubernetes.io/part-of: fullnet
{{- end -}}

{{- define "fullnet.selectorLabels" -}}
app.kubernetes.io/name: {{ include "fullnet.name" . }}
app.kubernetes.io/instance: {{ .Release.Name }}
{{- end -}}

{{- define "fullnet.serviceAccountName" -}}
{{- if .Values.serviceAccount.create -}}
{{- default (include "fullnet.fullname" .) .Values.serviceAccount.name -}}
{{- else -}}
{{- default "default" .Values.serviceAccount.name -}}
{{- end -}}
{{- end -}}

{{- define "fullnet.image" -}}
{{- $role := .role -}}
{{- $root := .root -}}
{{- $registry := $root.Values.image.registry -}}
{{- $repo := printf "%s-%s" $root.Values.image.repository $role -}}
{{- $digest := get (default dict $root.Values.image.digests) $role | default "" -}}
{{- if $digest -}}
{{- if not (regexMatch "^sha256:[0-9a-f]{64}$" $digest) -}}{{ fail "image.digests 必须使用 sha256 manifest 摘要" }}{{- end -}}
{{- if $registry -}}
{{- printf "%s/%s@%s" $registry $repo $digest -}}
{{- else -}}
{{- printf "%s@%s" $repo $digest -}}
{{- end -}}
{{- else -}}
{{- if $registry -}}
{{- printf "%s/%s:%s" $registry $repo $root.Values.image.tag -}}
{{- else -}}
{{- printf "%s:%s" $repo $root.Values.image.tag -}}
{{- end -}}
{{- end -}}
{{- end -}}

{{- define "fullnet.roleCount" -}}
{{- $count := 0 -}}
{{- if .Values.roles.api }}{{ $count = add $count 1 }}{{ end -}}
{{- if .Values.roles.worker }}{{ $count = add $count 1 }}{{ end -}}
{{- if .Values.roles.migrator }}{{ $count = add $count 1 }}{{ end -}}
{{- $count -}}
{{- end -}}

{{/* 所有角色发布共享集群预算。关闭 HPA 时按固定副本，Recreate 无新旧副本重叠。 */}}
{{- define "fullnet.poolReplicas" -}}
{{- $role := index .root.Values .role -}}
{{- $replicas := ternary $role.hpa.maxReplicas $role.replicaCount $role.hpa.enabled | int -}}
{{- if and $role.hpa.enabled (lt $replicas ($role.hpa.minReplicas | int)) -}}
  {{- fail (printf "%s HPA maxReplicas must cover minReplicas" .role) -}}
{{- end -}}
{{- if not .root.Values.logging.localFile.enabled -}}
  {{- $draining := index .root.Values.databaseConnectionBudget (printf "%sDrainingReplicas" .role) -}}
  {{- $replicas = add $replicas 1 $draining -}}
{{- end -}}
{{- if or (lt (int64 $replicas) 1) (gt (int64 $replicas) 2147483647) -}}
  {{- fail "pool replicas exceed supported range" -}}
{{- end -}}
{{- $replicas -}}
{{- end -}}

{{- define "fullnet.connectionBudgetNeeded" -}}
{{- $api := mul (include "fullnet.poolReplicas" (dict "root" . "role" "api")) .Values.databaseConnectionBudget.apiMaxPoolSize -}}
{{- $worker := mul (include "fullnet.poolReplicas" (dict "root" . "role" "worker")) .Values.databaseConnectionBudget.workerMaxPoolSize -}}
{{- $reserve := add .Values.databaseConnectionBudget.migrationReserve .Values.databaseConnectionBudget.operationsReserve -}}
{{- add $api (add $worker $reserve) -}}
{{- end -}}

{{- define "fullnet.distributedDatabase" -}}
{{- if has .Values.database.provider (list "TiDb" "OceanBase") -}}true{{- end -}}
{{- end -}}

{{/* 由 Chart 持有数据库类型和连接引用，显式环境变量优先于外部 envFrom。 */}}
{{- define "fullnet.databaseEnv" -}}
{{- $root := .root -}}
{{- $name := $root.Values.database.connectionSecretName -}}
{{- $key := $root.Values.database.connectionSecretKey -}}
{{- if and (eq .role "migrator") $root.Values.migrator.connectionSecretName -}}
  {{- $name = $root.Values.migrator.connectionSecretName -}}
  {{- $key = $root.Values.migrator.connectionSecretKey -}}
{{- end }}
- name: Database__Provider
  valueFrom:
    configMapKeyRef:
      name: {{ printf "%s-config" (include "fullnet.fullname" $root) | quote }}
      key: Database__Provider
- name: Database__ConnectionString
  valueFrom:
    secretKeyRef:
      name: {{ $name | quote }}
      key: {{ $key | quote }}
{{- if include "fullnet.distributedDatabase" $root }}
- name: Database__MySqlGuidStorageMode
  value: "Binary16"
{{- end }}
{{- if eq $root.Values.database.provider "OceanBase" }}
- name: Database__OceanBaseTenant
  value: {{ $root.Values.database.oceanBaseTenant | quote }}
{{- end }}
{{- end -}}

{{- define "fullnet.validate" -}}
{{- if and .Values.networkPolicy.metricsNamespace (not .Values.networkPolicy.enabled) -}}
  {{- fail "networkPolicy.metricsNamespace requires networkPolicy.enabled=true." -}}
{{- end -}}
{{- if lt (.Values.worker.messaging.cdcMonitoring.maximumSampleAgeSeconds | int) (add (.Values.worker.messaging.cdcMonitoring.pollSeconds | int) (.Values.worker.messaging.cdcMonitoring.sampleTimeoutSeconds | int)) -}}
  {{- fail "CDC monitoring maximumSampleAgeSeconds must cover pollSeconds plus sampleTimeoutSeconds." -}}
{{- end -}}
{{- $roleCount := include "fullnet.roleCount" . | int -}}
{{- $migrationSecret := .Values.migrator.connectionSecretName -}}
{{- if and $migrationSecret (or (eq $migrationSecret .Values.database.connectionSecretName) (eq $migrationSecret .Values.runtime.secretName)) -}}
  {{- fail "migrator.connectionSecretName must refer to a dedicated migration Secret." -}}
{{- end -}}
{{- if include "fullnet.distributedDatabase" . -}}
  {{- if or .Values.roles.api .Values.roles.worker (not .Values.roles.migrator) -}}
    {{- fail "TiDb and OceanBase require a Migrator-only release." -}}
  {{- end -}}
  {{- if .Values.migrator.seedArgs -}}
    {{- fail "migrator.seedArgs must be empty for TiDb and OceanBase." -}}
  {{- end -}}
  {{- if not $migrationSecret -}}
    {{- fail "migrator.connectionSecretName must refer to a dedicated migration Secret for TiDb and OceanBase." -}}
  {{- end -}}
{{- end -}}
{{- if and (eq .Values.database.provider "OceanBase") (or (not .Values.database.oceanBaseTenant) (eq (lower .Values.database.oceanBaseTenant) "sys")) -}}
  {{- fail "database.oceanBaseTenant must name an OceanBase business tenant." -}}
{{- end -}}
{{- if ne (gt (.Values.logging.indexRouteVersion | int) 0) (gt (.Values.logging.indexRetentionDays | int) 0) -}}
  {{- fail "logging.indexRouteVersion and logging.indexRetentionDays must be configured together." -}}
{{- end -}}
{{- if not (or (eq .Values.dotnetEnvironment "Production") (eq .Values.dotnetEnvironment "Staging") (eq .Values.dotnetEnvironment "Development")) -}}
  {{- fail "dotnetEnvironment must be Production, Staging or Development." -}}
{{- end -}}
{{- if and .Values.production (ne .Values.dotnetEnvironment "Production") -}}
  {{- fail "dotnetEnvironment must be Production when production=true." -}}
{{- end -}}
{{- if and (not .Values.production) (eq .Values.dotnetEnvironment "Production") -}}
  {{- fail "dotnetEnvironment must be Staging or Development for non-production logging ingress." -}}
{{- end -}}
{{- if and .Values.production (eq .Values.logging.ingress "Local") (not .Values.logging.localFile.enabled) -}}
  {{- fail "logging.ingress=Local requires logging.localFile.enabled in production." -}}
{{- end -}}
{{- if .Values.logging.localFile.enabled -}}
  {{- if ne .Values.logging.ingress "Local" -}}{{- fail "logging.localFile.enabled requires logging.ingress=Local." -}}{{- end -}}
  {{- if not .Values.logging.localFile.existingClaimName -}}{{- fail "logging.localFile.existingClaimName is required." -}}{{- end -}}
  {{- if or (and .Values.roles.api (or (ne (.Values.api.replicaCount | int) 1) .Values.api.hpa.enabled)) (and .Values.roles.worker (or (ne (.Values.worker.replicaCount | int) 1) .Values.worker.hpa.enabled)) -}}
    {{- fail "Local file storage requires one replica per role and API/Worker HPA disabled; use separate releases/volumes for multiple instances." -}}
  {{- end -}}
  {{- if lt (.Values.logging.localFile.maxDirectoryBytes | float64) (mul (.Values.logging.localFile.fileSizeLimitBytes | int64) 2 | float64) -}}
    {{- fail "logging.localFile.maxDirectoryBytes must hold two complete log files." -}}
  {{- end -}}
{{- end -}}
{{- if and (eq .Values.logging.ingress "ApplicationKafka") (not .Values.logging.kafka.configurationSecretName) -}}
  {{- fail "logging.kafka.configurationSecretName is required for ApplicationKafka." -}}
{{- end -}}
{{- if and (eq .Values.logging.ingress "ApplicationKafka") (eq (.Values.logging.indexRouteVersion | int) 0) -}}
  {{- fail "logging.ingress=ApplicationKafka requires logging.indexRouteVersion and logging.indexRetentionDays." -}}
{{- end -}}
{{- if and (ne .Values.logging.ingress "Collector") .Values.roles.migrator -}}
  {{- fail "Migrator uses its console output; Local and ApplicationKafka logging ingress are supported only for API or Worker releases." -}}
{{- end -}}
{{- if .Values.production -}}
  {{- if ne $roleCount 1 -}}
    {{- fail "production Full.NET releases must enable exactly one role (api|worker|migrator); use three independent releases." -}}
  {{- end -}}
  {{- if not .Values.edgeProtection.declared -}}
    {{- fail "production requires edgeProtection.declared=true with an external CDN/WAF/API Gateway or distributed rate-limit service." -}}
  {{- end -}}
  {{- if or (le (.Values.edgeProtection.globalRateLimitPerSecond | int) 0) (le (.Values.edgeProtection.globalBurst | int) 0) (le (.Values.edgeProtection.globalConcurrentConnections | int) 0) -}}
    {{- fail "production edgeProtection must set positive globalRateLimitPerSecond, globalBurst, and globalConcurrentConnections." -}}
  {{- end -}}
  {{- if not (or (eq .Values.edgeProtection.unavailablePolicy "fail-closed") (eq .Values.edgeProtection.unavailablePolicy "fail-open")) -}}
    {{- fail "edgeProtection.unavailablePolicy must be fail-closed or fail-open." -}}
  {{- end -}}
  {{- $perReplica := .Values.applicationRateLimiting.globalApiPermitLimitPerMinutePerReplica | int -}}
  {{- $scaled := mul $perReplica (ternary .Values.api.hpa.maxReplicas .Values.api.replicaCount .Values.api.hpa.enabled) -}}
  {{- $globalPerMinute := mul (.Values.edgeProtection.globalRateLimitPerSecond | int) 60 -}}
  {{- if gt $scaled $globalPerMinute -}}
    {{- fail (printf "applicationRateLimiting scaled to api maxReplicas (%d) exceeds edge global rate budget (%d/min)." $scaled $globalPerMinute) -}}
  {{- end -}}
{{- end -}}

{{- $needed := include "fullnet.connectionBudgetNeeded" . | int -}}
{{- $budget := .Values.databaseConnectionBudget.total | int -}}
{{- if gt $needed $budget -}}
  {{- fail (printf "database connection budget exceeded: need %d but total=%d (API and Worker pools including rollout, draining, migration and operations)." $needed $budget) -}}
{{- end -}}

{{- if lt (.Values.databaseConnectionBudget.apiAuthorizationReadReserve | int) 0 -}}
  {{- fail "apiAuthorizationReadReserve must not be negative." -}}
{{- end -}}
{{- $budget := .Values.databaseConnectionBudget -}}
{{- range $role := list "api" "worker" -}}
  {{- $normal := index $budget (printf "%sPermitLimit" $role) | int -}}
  {{- range $group := list "Tenant" "Bulk" -}}
    {{- $key := printf "%s%sPermitLimit" $role $group -}}
    {{- if ge (index $budget $key | int) $normal -}}
      {{- fail (printf "%s must leave ordinary database permits for other work." $key) -}}
    {{- end -}}
  {{- end -}}
{{- end -}}
{{- $apiProcessNeeded := add (.Values.databaseConnectionBudget.apiPermitLimit | int) (add (.Values.databaseConnectionBudget.healthReserve | int) (.Values.databaseConnectionBudget.apiAuthorizationReadReserve | int)) -}}
{{- if gt $apiProcessNeeded (.Values.databaseConnectionBudget.apiMaxPoolSize | int) -}}
  {{- fail (printf "api database admission plus health reserve requires %d connections but apiMaxPoolSize=%d." $apiProcessNeeded (.Values.databaseConnectionBudget.apiMaxPoolSize | int)) -}}
{{- end -}}
{{- $workerProcessNeeded := add (.Values.databaseConnectionBudget.workerPermitLimit | int) (add (.Values.databaseConnectionBudget.healthReserve | int) (.Values.databaseConnectionBudget.workerCriticalReserve | int)) -}}
{{- if gt $workerProcessNeeded (.Values.databaseConnectionBudget.workerMaxPoolSize | int) -}}
  {{- fail (printf "worker database admission plus health/critical reserves requires %d connections but workerMaxPoolSize=%d." $workerProcessNeeded (.Values.databaseConnectionBudget.workerMaxPoolSize | int)) -}}
{{- end -}}

{{- if and .Values.api.hpa.customMetrics.enabled (not .Values.api.hpa.customMetrics.adapterInstalledAndVerified) -}}
  {{- fail "api.hpa.customMetrics requires adapterInstalledAndVerified=true with a verified Metrics Adapter query/metricName." -}}
{{- end -}}
{{- if and .Values.worker.hpa.customMetrics.enabled (not .Values.worker.hpa.customMetrics.adapterInstalledAndVerified) -}}
  {{- fail "worker.hpa.customMetrics requires adapterInstalledAndVerified=true with a verified Metrics Adapter query/metricName." -}}
{{- end -}}

{{- if .Values.api.kafkaReplay.enabled -}}
  {{- if not .Values.roles.api -}}
    {{- fail "api.kafkaReplay.enabled=true is valid only for the API role release." -}}
  {{- end -}}
  {{- if eq .Values.api.kafkaReplay.bootstrapSecretName "" -}}
    {{- fail "api.kafkaReplay.bootstrapSecretName is required when API Kafka replay is enabled." -}}
  {{- end -}}
  {{- if eq .Values.api.kafkaReplay.securityProtocol "SaslSsl" -}}
    {{- if or (eq .Values.api.kafkaReplay.saslMechanism "") (eq .Values.api.kafkaReplay.saslUsernameSecretName "") (eq .Values.api.kafkaReplay.saslPasswordSecretName "") -}}
      {{- fail "api.kafkaReplay SaslSsl requires saslMechanism and username/password Secret names." -}}
    {{- end -}}
  {{- end -}}
{{- end -}}

{{- $affinityOptional := and (eq .Values.realtime.transportMode "WebSocketsOnly") .Values.realtime.skipNegotiation -}}
{{- if and (not .Values.realtime.requireSessionAffinity) (not $affinityOptional) -}}
  {{- fail "realtime.requireSessionAffinity may be false only when transportMode=WebSocketsOnly and skipNegotiation=true." -}}
{{- end -}}
{{- if and .Values.realtime.skipNegotiation (ne .Values.realtime.transportMode "WebSocketsOnly") -}}
  {{- fail "realtime.skipNegotiation requires transportMode=WebSocketsOnly." -}}
{{- end -}}

{{- if or .Values.roles.api .Values.roles.worker -}}
  {{- if or (empty .Values.dataProtection.certificateSecretName) (empty .Values.dataProtection.certificateSecretKey) (empty .Values.dataProtection.certificatePasswordSecretKey) -}}
    {{- fail "API/Worker require Data Protection certificate Secret name, certificate key and password key." -}}
  {{- end -}}
  {{- if and (eq .Values.dataProtection.existingClaimName "") (not .Values.dataProtection.persistence.create) -}}
    {{- fail "API/Worker require dataProtection.existingClaimName or persistence.create with a verified RWX StorageClass." -}}
  {{- end -}}
  {{- if and .Values.dataProtection.persistence.create (not .Values.dataProtection.persistence.storageClassVerifiedRwxSnapshotBackup) -}}
    {{- fail "creating a Data Protection PVC requires persistence.storageClassVerifiedRwxSnapshotBackup=true." -}}
  {{- end -}}
{{- end -}}

{{- if ne (.Values.worker.maxConcurrency | int) 1 -}}
  {{- if .Values.production -}}
    {{- fail "production worker.maxConcurrency must remain 1." -}}
  {{- end -}}
{{- end -}}

{{- if and .Values.roles.worker (eq .Values.worker.messaging.mode "HybridKafka") -}}
  {{- if eq .Values.worker.messaging.kafka.bootstrapSecretName "" -}}
    {{- fail "worker.messaging.kafka.bootstrapSecretName is required when worker.messaging.mode is HybridKafka." -}}
  {{- end -}}
  {{- if and (eq .Values.worker.messaging.kafka.consumerGroupProtocol "Consumer") (lt (.Values.worker.messaging.kafka.brokerMajorVersion | int) 4) -}}
    {{- fail "worker.messaging.kafka.brokerMajorVersion must be at least 4 when consumerGroupProtocol is Consumer." -}}
  {{- end -}}
  {{- if and (eq .Values.worker.messaging.kafka.classicPartitionAssignment "CooperativeSticky") (not .Values.worker.messaging.kafka.cooperativeStickyMigrationCompleted) -}}
    {{- fail "worker.messaging.kafka.cooperativeStickyMigrationCompleted=true is required before enabling CooperativeSticky." -}}
  {{- end -}}
  {{- if lt (.Values.worker.messaging.kafka.producerQueueMaxKbytes | int) 1024 -}}
    {{- fail "worker.messaging.kafka.producerQueueMaxKbytes must be at least 1024 KiB." -}}
  {{- end -}}
  {{- if ge (.Values.worker.messaging.kafka.consumerBufferLowWatermark | int) (.Values.worker.messaging.kafka.consumerBufferHighWatermark | int) -}}
    {{- fail "worker.messaging.kafka.consumerBufferLowWatermark must be less than consumerBufferHighWatermark." -}}
  {{- end -}}
  {{- if ge (.Values.worker.messaging.kafka.partitionBufferLowWatermark | int) (.Values.worker.messaging.kafka.partitionBufferHighWatermark | int) -}}
    {{- fail "worker.messaging.kafka.partitionBufferLowWatermark must be less than partitionBufferHighWatermark." -}}
  {{- end -}}
  {{- if gt (.Values.worker.messaging.kafka.partitionKeyConcurrencySlots | int) (.Values.worker.messaging.kafka.partitionBufferHighWatermark | int) -}}
    {{- fail "worker.messaging.kafka.partitionKeyConcurrencySlots cannot exceed partitionBufferHighWatermark." -}}
  {{- end -}}
  {{- if and .Values.production (eq .Values.worker.messaging.kafka.offsetCommitMode "PeriodicWatermark") (not .Values.worker.messaging.kafka.periodicOffsetCommitVerified) -}}
    {{- fail "worker.messaging.kafka.periodicOffsetCommitVerified=true is required before PeriodicWatermark in production." -}}
  {{- end -}}
{{- end -}}

{{- $codegenEnabled := .Values.codeGeneration.apply.enabled -}}
{{- if and .Values.roles.api .Values.codeGeneration.artifacts.enabled (empty .Values.codeGeneration.artifacts.existingClaimName) -}}
  {{- fail "CodeGeneration archives require codeGeneration.artifacts.existingClaimName with shared durable storage and consistent file leases." -}}
{{- end -}}
{{- if and $codegenEnabled (or .Values.roles.api .Values.roles.worker) -}}
  {{- if and (eq .Values.codeGeneration.workspace.existingClaimName "") (not .Values.codeGeneration.workspace.persistence.create) -}}
    {{- fail "CodeGeneration Apply requires codeGeneration.workspace.existingClaimName or workspace.persistence.create with storageClassVerifiedRwxSnapshotBackup=true." -}}
  {{- end -}}
  {{- if and .Values.codeGeneration.workspace.persistence.create (not .Values.codeGeneration.workspace.persistence.storageClassVerifiedRwxSnapshotBackup) -}}
    {{- fail "creating a CodeGeneration workspace PVC requires workspace.persistence.storageClassVerifiedRwxSnapshotBackup=true." -}}
  {{- end -}}
{{- end -}}
{{- end -}}

{{- define "fullnet.sessionAffinityEnabled" -}}
{{- if and (eq .Values.realtime.transportMode "WebSocketsOnly") .Values.realtime.skipNegotiation -}}
{{- .Values.realtime.requireSessionAffinity -}}
{{- else -}}
true
{{- end -}}
{{- end -}}

{{- define "fullnet.codeGenerationApplyEnabled" -}}
{{- if .Values.codeGeneration.apply.enabled -}}true{{- else -}}false{{- end -}}
{{- end -}}

{{- define "fullnet.codeGenerationWorkspaceClaimName" -}}
{{- if .Values.codeGeneration.workspace.existingClaimName -}}
{{- .Values.codeGeneration.workspace.existingClaimName -}}
{{- else -}}
{{- include "fullnet.fullname" . }}-codegeneration-workspace{{- end -}}
{{- end -}}
