# 仅供 MessagingKindCutover 调用。每轮独立集群和网络，不加载用户的 kubeconfig。
#requires -Version 7.4
$ErrorActionPreference='Stop'
$PSNativeCommandUseErrorActionPreference=$false
# kubectl 始终输出 UTF-8。继承 Windows 控制台代码页会把中文标点和 JSON 引号解码为同一字符。
[Console]::OutputEncoding=$OutputEncoding=[Text.UTF8Encoding]::new($false)
$r=$env:FULLNET_MESSAGING_EVIDENCE_DIR
$fixture=[Console]::ReadLine() | ConvertFrom-Json -AsHashtable
$nativeHosts=if($env:FULLNET_KIND_NATIVE_HOSTS){ConvertFrom-Json -InputObject $env:FULLNET_KIND_NATIVE_HOSTS -AsHashtable}
if(!$fixture.password -or !$fixture.settings -or !(Test-Path -LiteralPath $r -PathType Container)){ throw '缺少本轮夹具输入' }
if($fixture.provider -notin 'SqlServer','MySql'){throw '未知数据库提供程序'}
$dbPort=if($fixture.provider -eq 'MySql'){3306}else{1433}
$forwards=@{}
$attached=@()
$env:DOCKER_CONTEXT='desktop-linux'
Remove-Item Env:DOCKER_HOST -ErrorAction SilentlyContinue
$kind=(Get-Command kind.exe -CommandType Application).Source
$helm=(Get-Command helm.exe -CommandType Application).Source
$env:FULLNET_HELM_BINARY=$helm
$run='fn-cdc-'+[guid]::NewGuid().ToString('N').Substring(0,9)
$kube=Join-Path $env:TEMP "$run.config"
$env:KUBECONFIG=$kube
$network="$run-net"
$env:KIND_EXPERIMENTAL_DOCKER_NETWORK=$network
$ns='window-test'
$deploymentRoot=if($env:FULLNET_KIND_DEPLOYMENT_ROOT){(Resolve-Path -LiteralPath $env:FULLNET_KIND_DEPLOYMENT_ROOT).Path}else{(Get-Location).Path}
$chart=(Resolve-Path -LiteralPath (Join-Path $deploymentRoot 'deploy/helm/fullnet')).Path
$renderScript=Join-Path $deploymentRoot 'eng/deploy/Render-FullNetCdcWindow.mjs'
$windowTemplate=Join-Path $deploymentRoot 'deploy/messaging/cdc-cutover-pod.tpl'
$nodeImage='kindest/node:v1.34.0@sha256:7416a61b42b1662ca6ca89f02028ac133a309a2a30ba309614e8ec94d976dc5a'
$control="$run-control-plane"
$images=@{}
$proof=[ordered]@{run=$run;provider=$fixture.provider;nodeImage=$nodeImage;started=[datetimeoffset]::UtcNow;passed=$false;clean=$false}
$proofPath=Join-Path $r "$run.json"
function Step($message){Add-Content -LiteralPath "$r/kind.log" -Value "$([datetimeoffset]::UtcNow.ToString('o')) $message"}
function Docker-Run {
  $result=& docker --context desktop-linux @args 2>&1
  if($LASTEXITCODE -ne 0){throw "docker $($args[0]) failed: $($result -join ' ')"}
  return ($result -join [char]10)
}
function Invoke-LocalCluster {
  $result=& kubectl --kubeconfig $kube --context "kind-$run" --namespace $ns @args 2>&1
  if($LASTEXITCODE -ne 0){throw "kubectl $($args[0]) failed: $($result -join ' ')"}
  return ($result -join [char]10)
}
function New-Resource($object) {
  $body=$object | ConvertTo-Json -Depth 70 -Compress
  $result=$body | & kubectl --kubeconfig $kube --context "kind-$run" --namespace $ns create -f - 2>&1
  if($LASTEXITCODE -ne 0){if($object.kind -eq 'Secret'){throw 'fixture secret failed'};throw "Create $($object.kind) failed: $result"}
}
function New-LocalSecret($name,$items){
  New-Resource @{apiVersion='v1';kind='Secret';metadata=@{name=$name;namespace=$ns};stringData=$items}
}
function Get-Inputs {
  $files=@((Get-ChildItem $chart -File -Recurse).FullName)+$renderScript,$windowTemplate
  foreach($f in $files){$hash=Get-FileHash -LiteralPath $f; "$($hash.Hash) $($hash.Path)"}
}
function New-HostImage($role){
  $hostName="Full.NET.Host.$role"
  if($nativeHosts){
    $native=$nativeHosts[$role]
    if(!$native -or (Split-Path -Leaf $native.executable) -cne $hostName){throw "native input missing: $role"}
    $folder=(Resolve-Path (Split-Path -Parent $native.executable)).Path
    $artifact=Join-Path $folder $hostName
    $base='mcr.microsoft.com/dotnet/runtime-deps:11.0.0@sha256:bb627767cb43e5a2112d5d1076e459a70e91aa6ac2ec3150d5fd3d842343bfeb'
    $copy='COPY --chmod=755 . /app/'
    $entry='ENTRYPOINT ["/app/'+$hostName+'"]'
  }else{
    $folder=(Resolve-Path "$env:FULLNET_MESSAGING_BUILD_ROOT/bin/$hostName/release").Path
    $artifact=Join-Path $folder "$hostName.dll"
    $base='mcr.microsoft.com/dotnet/aspnet:11.0.0@sha256:529e320c926237e4e65460db697c580d8f83c0c573bb340e6846a7e8d46cb8bf'
    $copy='COPY . /app/'
    $entry='ENTRYPOINT ["dotnet","/app/'+$hostName+'.dll"]'
  }
  $image="$run-$($role.ToLowerInvariant()):local"
  $file=Join-Path $r "Image-$role.Dockerfile"
  $before=(Get-FileHash -LiteralPath $artifact).Hash.ToLowerInvariant()
  if($nativeHosts -and $before -cne $native.sha256){throw "native publication hash mismatch: $role"}
  Set-Content -LiteralPath $file -Encoding utf8NoBOM -Value @("FROM $base",'WORKDIR /app',$copy,'USER 1654',$entry)
  Set-Content -LiteralPath "$file.dockerignore" -Encoding utf8NoBOM -Value @('linux-x64','win-x64','*.exe','*.pdb','*.dbg','*.pfx','*.key','*.pem','*.log','*.dmp','*.trx')
  $null=Docker-Run build --quiet --provenance=false --network none --load -f $file -t $image $folder
  $images[$role]=$image
  $digest=Docker-Run image inspect --format '{{.Id}}' $image
  if($before -ne (Get-FileHash -LiteralPath $artifact).Hash -or $digest -notmatch '^sha256:[0-9a-f]{64}$'){throw 'image inputs changed'}
  $proof[$role]=@{artifactSha256=$before;image=$digest;runtime=$(if($nativeHosts){'NativeAot'}else{'Jit'})}
  if($nativeHosts){$proof[$role].publishHead=$native.head}
}

# 核验实际运行进程，避免用镜像标签、Helm 配置或构建产物代替 Pod 内执行证据。
function Assert-NativePod($pod,$role){
  if(!$nativeHosts){return}
  $name=$pod.metadata.name
  # 把分隔符作为普通字符串传给包装函数，避免 PowerShell 在到达 kubectl 之前消耗它。
  $exeArgs=@('exec',$name,'--','readlink','/proc/1/exe')
  $hashArgs=@('exec',$name,'--','sha256sum','/proc/1/exe')
  $exe=Invoke-LocalCluster @exeArgs
  $actual=(Invoke-LocalCluster @hashArgs) -split '\s+' | Select-Object -First 1
  if($exe -cne "/app/Full.NET.Host.$role" -or $actual -cne $nativeHosts[$role].sha256){
    throw "unexpected running native host: $name"
  }
  @{time=[datetimeoffset]::UtcNow;pod=$name;uid=$pod.metadata.uid;role=$role;executable=$exe;sha256=$actual} |
    ConvertTo-Json -Compress | Add-Content -LiteralPath "$r/native-pods.jsonl"
}
function Publish-Role($role){
  $values=@{production=$false;dotnetEnvironment='Development';roles=@{$role=$true};image=@{repository=$run;tag='local';pullPolicy='Never';digests=@{$role=$proof[$role].image}}
    networkPolicy=@{enabled=$true};runtime=@{configMapName='cdc-settings'}
    database=@{provider=$fixture.provider;connectionSecretName="cdc-$role-db"}
    # 单节点批量启动多个轮询任务，只增加本地有界等待名额，保留连接池、并发许可、预留和超时。
    databaseConnectionBudget=@{workerQueueLimit=$(if($nativeHosts){48}elseif($fixture.provider -eq 'MySql' -and $fixture.shadowEvents.Count -gt 1){24}else{8})}
    dataProtection=@{existingClaimName='cdc-keys'}
    api=@{replicaCount=2;preStopSleepSeconds=0;terminationGracePeriodSeconds=10;hpa=@{enabled=$false;maxReplicas=11};ingress=@{enabled=$false};topologySpreadConstraints=@{enabled=$false}}
    worker=@{replicaCount=2;hpa=@{enabled=$false};preStopSleepSeconds=0;terminationGracePeriodSeconds=30
      topologySpreadConstraints=@{enabled=$false};messaging=@{mode='HybridKafka';kafka=@{bootstrapSecretName='kind-broker'}}}}
  $file=Join-Path $r "$run-$role-values.json"
  $values | ConvertTo-Json -Depth 20 | Set-Content $file -Encoding utf8NoBOM
  $result=& $helm --kubeconfig $kube --kube-context "kind-$run" --namespace $ns install "cdc-$role" $chart -f $file 2>&1
  if($LASTEXITCODE){throw "helm $role failed: $result"}
}

# 每个客户端固定转发到单一 Pod，避免 Service 负载均衡掩盖配置错误。
function Start-PodForward($pod){
  $forwardLog=Join-Path $r "$pod-forward.log"
  $forward=Start-Process -WindowStyle Hidden -PassThru -FilePath (Get-Command kubectl.exe).Source -ArgumentList @('--kubeconfig',$kube,'--context',"kind-$run",'-n',$ns,'port-forward','--address','127.0.0.1',"pod/$pod",':8080') -RedirectStandardOutput $forwardLog -RedirectStandardError "$forwardLog.err"
  $forwards[$pod]=$forward
  for($index=0;$index -lt 50;$index++){
    $line=Get-Content $forwardLog -Raw -ErrorAction SilentlyContinue
    if($line -match '127\.0\.0\.1:(\d+) -> 8080'){break}
    Start-Sleep -Milliseconds 200
  }
  if(!$line -or $line -notmatch '127\.0\.0\.1:(\d+) -> 8080'){throw "port forward unavailable for $pod"}
  return $Matches[1]
}
function Stop-PodForward($pod){
  $p=$forwards[$pod]
  if(!$p.HasExited){$p.Kill();$p.WaitForExit()}
  $p.Dispose()
  $forwards.Remove($pod)
}
function Assert-Endpoints {
  $slices=(Invoke-LocalCluster get endpointslices -l 'kubernetes.io/service-name=cdc-api-fullnet-api' -o json | ConvertFrom-Json).items
  $uids=@($slices | ForEach-Object endpoints | ForEach-Object {$_.targetRef.uid} | Sort-Object -Unique)
  if($uids.Count -ne 2 -or (Compare-Object $residentIds $uids)){throw "unexpected business endpoints: $uids"}
  if(@($slices | ForEach-Object endpoints | Where-Object {!$_.conditions.ready}).Count){throw 'business endpoint not ready'}
  Step "business endpoint UIDs $uids"
  $proof.endpointChecks+=1
}
function Read-Command($expected){
  if([Console]::ReadLine() -ne $expected){throw "expected $expected"}
}
# 只保留诊断所需的结构化字段，排除消息正文、配置值及连接串。
function Read-WorkerIssues($lines) {
  foreach($line in $lines){
    if(!$line.StartsWith('{')){continue}
    $entry=ConvertFrom-Json -InputObject $line -AsHashtable -ErrorAction Stop
    if($entry -and $entry['@l'] -in 'Warning','Error','Fatal'){
      [ordered]@{time=$entry['@t'];level=$entry['@l'];message=$entry['@mt'];source=$entry.SourceContext;consumer=$entry.ConsumerName
        topic=$entry.Topic;failure=$entry.FailureType;code=$entry.ErrorCode;exception=($entry['@x'] -split ':|\r|\n')[0]
        statement=$entry.StatementName;databaseCode=$entry.DatabaseErrorCode;reason=$entry.ReasonCode}
    }
  }
}
function Save-WorkerDiagnostics($file="worker-diagnostics.json") {
  $pods=(Invoke-LocalCluster get pods -l app.kubernetes.io/component=worker -o json|ConvertFrom-Json).items
  $workers=foreach($pod in $pods){
    Assert-NativePod $pod 'Worker'
    $name=$pod.metadata.name
    $lines=(Invoke-LocalCluster logs $name --tail=5000).Split([char]10)
    $status=$pod.status.containerStatuses[0]
    $worker=[ordered]@{pod=$name;ready=$status.ready;restarts=$status.restartCount;lines=$lines.Count;issues=@(Read-WorkerIssues $lines)}
    if($status.restartCount -gt 0){
      $exit=$status.lastState.terminated
      $worker.previousExit=[ordered]@{reason=$exit.reason;exitCode=$exit.exitCode;signal=$exit.signal
        startedAt=$exit.startedAt;finishedAt=$exit.finishedAt}
      try{
        $events=(Invoke-LocalCluster get events --field-selector "involvedObject.uid=$($pod.metadata.uid)" -o json|ConvertFrom-Json).items
        $worker.eventReasons=@($events | ForEach-Object { [ordered]@{type=$_.type;reason=$_.reason;count=$_.count} })
        $previous=(Invoke-LocalCluster logs $name --previous --tail=5000).Split([char]10)
        $worker.previousIssues=@(Read-WorkerIssues $previous)
      }catch{
        Step "previous Worker diagnostics unavailable: $name"
      }
    }
    $worker
  }
  ConvertTo-Json -InputObject @($workers) -Depth 6 | Set-Content "$r/$file"
  # 既检查 Broker 上的真实分配，也检查从启动到回退的日志，避免瞬时错误被后续成功覆盖。
  if(@($workers).Count -ne 2){throw 'expected two Worker pods'}
  foreach($worker in $workers){
    if(!$worker.ready -or $worker.restarts -ne 0 -or $worker.lines -le 1 -or $worker.lines -ge 5000){
      throw "incomplete Worker diagnostics: $($worker.pod)"
    }
    $failures=@($worker.issues | Where-Object {
      $_.source -in 'Full.NET.Messaging.Kafka.KafkaConsumerWorker','Full.NET.Messaging.Kafka.KafkaDeadLetterProjectionWorker' -or
      $_.databaseCode -in 'admission_rejected','1205','1213' -or $_.exception -eq 'ServiceCapacityExceededException'
    })
    Step "worker $($worker.pod) lines=$($worker.lines) warningsAndErrors=$($worker.issues.Count) workerFailures=$($failures.Count)"
    if($failures.Count){throw "Worker diagnostics failed: $($worker.pod)"}
  }
}
$proof.endpointChecks=0
$inputs=Get-Inputs
$inputs | Set-Content "$r/$run-inputs.txt"
$dp='Fn9!'+[guid]::NewGuid().ToString('N')
$cluster=$false
try{
  New-HostImage 'Api'
  New-HostImage 'Worker'
  $null=Docker-Run network create --label "fullnet.cdc=$run" $network
  Step 'creating kind'
  & $kind create cluster --name $run --image $nodeImage --kubeconfig $kube --wait 110s
  if($LASTEXITCODE){throw 'kind create failed'}
  $cluster=$true
  $null=Invoke-LocalCluster create namespace $ns
  $node=(Invoke-LocalCluster get nodes -o json|ConvertFrom-Json).items
  if(@($node).Count -ne 1 -or $node[0].metadata.name -ne $control){throw 'unknown node'}
  $proof.version=$node[0].status.nodeInfo.kubeletVersion
  $null=Docker-Run run -d --name "$run-redis" --network $network --label "fullnet.cdc=$run" --memory 256m redis:8.6 redis-server --save '' --appendonly no
  # 限定为本轮 Testcontainers 容器，保留原网络的默认路由。
  $endpoints=@{'cdc-sql'=@($fixture.sql,$dbPort);'cdc-connect'=@($fixture.connect,8083);'cdc-redis'=@("$run-redis",6379)}
  $brokerNames=@($fixture.brokers.Keys | Sort-Object)
  if(($brokerNames -join ',') -notin 'kafka','kafka,kafka2,kafka3'){throw 'unknown Kafka fixture topology'}
  foreach($name in $brokerNames){$endpoints[$name]=@($fixture.brokers[$name],9092)}
  $containers=@($fixture.sql,$fixture.connect)+@($fixture.brokers.Values)
  foreach($id in $containers){
    if($id -notmatch '^[a-f0-9]{64}$' -or (Docker-Run inspect --format '{{index .Config.Labels "org.testcontainers"}}' $id) -ne 'true'){throw 'unknown container'}
    $null=Docker-Run network connect --gw-priority -1 $network $id
    $attached+=$id
  }
  Step 'loading images'
  & $kind load docker-image --name $run @($images.Values)
  if($LASTEXITCODE){throw 'kind load failed'}
  foreach($role in 'Api','Worker'){
    $repo="docker.io/library/$run-$($role.ToLowerInvariant())"
    $digest=$proof[$role].image
    $imageInfo=Docker-Run exec $control ctr -n k8s.io images ls
    if($imageInfo -notmatch [regex]::Escape("$repo@$digest")){
      $null=Docker-Run exec $control ctr -n k8s.io images tag "$($repo):local" "$repo@$digest"
    }
    $detail=Docker-Run exec $control crictl inspecti "$repo@$digest" |ConvertFrom-Json
    if(!$detail.status.id){throw 'image alias not found'}
  }
  $certKey=[System.Security.Cryptography.RSA]::Create(2048)
  $request=[System.Security.Cryptography.X509Certificates.CertificateRequest]::new('CN=kind-test',$certKey,[System.Security.Cryptography.HashAlgorithmName]::SHA256,[System.Security.Cryptography.RSASignaturePadding]::Pkcs1)
  $cert=$request.CreateSelfSigned([datetimeoffset]::UtcNow.AddMinutes(-5),[datetimeoffset]::UtcNow.AddDays(1))
  $pfx=$cert.Export([System.Security.Cryptography.X509Certificates.X509ContentType]::Pfx,$dp)
  New-Resource @{apiVersion='v1';kind='Secret';metadata=@{name='fullnet-dp-cert';namespace=$ns};data=@{'certificate.pfx'=[Convert]::ToBase64String($pfx)};stringData=@{password=$dp}}
  $cert.Dispose();$certKey.Dispose()
  function New-ExternalService($name,$ip,$port){
    New-Resource @{apiVersion='v1';kind='Service';metadata=@{namespace=$ns;name=$name};spec=@{ports=@(@{name='tcp';port=$port;targetPort=$port;protocol='TCP'})}}
    New-Resource @{apiVersion='discovery.k8s.io/v1';kind='EndpointSlice';metadata=@{namespace=$ns;name="$name-docker";labels=@{'kubernetes.io/service-name'=$name;'endpointslice.kubernetes.io/managed-by'='fullnet-local-window'}};addressType='IPv4';ports=@(@{name='tcp';port=$port;protocol='TCP'});endpoints=@(@{addresses=@($ip);conditions=@{ready=$true}})}
  }
  # 平台出站策略仅放行本轮私网中的精确地址和端口，保留 Chart 策略。
  $outbound=@()
  foreach($service in $endpoints.Keys){
    $id,$port=$endpoints[$service]
    $ip=((Docker-Run inspect --format '{{json .NetworkSettings.Networks}}' $id)|ConvertFrom-Json -AsHashtable)[$network].IPAddress
    if(!$ip){throw 'no test IP'}
    New-ExternalService $service $ip $port
    $outbound+=@{to=@(@{ipBlock=@{cidr="$ip/32"}});ports=@(@{protocol='TCP';port=$port})}
  }
  foreach($role in 'api','worker'){
    New-Resource @{apiVersion='networking.k8s.io/v1';kind='NetworkPolicy';metadata=@{name="fixture-$role-egress";namespace=$ns};spec=@{podSelector=@{matchLabels=@{'app.kubernetes.io/instance'="cdc-$role";'app.kubernetes.io/name'='fullnet'}};policyTypes=@('Egress');egress=$outbound}}
  }
  $proof.brokerCount=$brokerNames.Count
  New-LocalSecret 'kind-broker' @{bootstrapServers=(($brokerNames | ForEach-Object {"${_}:9092"}) -join ',')}
  $redisIp='cdc-redis.window-test.svc.cluster.local'
  New-LocalSecret 'fullnet-cache-redis' @{connectionString="$($redisIp):6379,abortConnect=false,defaultDatabase=0"}
  New-LocalSecret 'fullnet-realtime-redis' @{connectionString="$($redisIp):6379,abortConnect=false,defaultDatabase=1"}
  $connection=if($fixture.provider -eq 'MySql'){
    "Server=cdc-sql;Port=3306;Database=fullnet_kind_window;User ID=root;Password=$($fixture.password);SslMode=Required;Connection Timeout=30;"
  }else{
    "Server=cdc-sql,1433;Initial Catalog=fullnet_kind_window;User Id=sa;Password=$($fixture.password);Encrypt=True;TrustServerCertificate=True;Connect Timeout=30;"
  }
  New-LocalSecret 'cdc-api-db' @{connectionString=($connection+'Max Pool Size=40')}
  New-LocalSecret 'cdc-worker-db' @{connectionString=($connection+'Max Pool Size=10')}
  $settings=@{
    'Identity__AllowDevelopmentEphemeralSigningKey'='true';'Identity__RequireSecureCookies'='false';'Identity__AllowedOrigins__0'='http://localhost';
    'Identity__SessionLoginPolicy'='AllowMultiple';'Identity__LoginRateLimitPermitLimitPerMinute'='1000';
    'Tenancy__HostDomains__0'='localhost';'Realtime__Enabled'='false';'Files__Local__RootPath'='/tmp/files';
    'Identity__EnableRemoteSuperAdministratorManagement'='true'
    'OutboxWorker__PollMilliseconds'='100';'OutboxWorker__MaximumIdlePollMilliseconds'='100'
  }
  foreach($key in $fixture.settings.Keys){
    if($key -eq 'Messaging:DeliveryCutover:Enabled'){continue}
    $settings[$key.Replace(':','__')]=$fixture.settings[$key]
  }
  New-Resource @{apiVersion='v1';kind='ConfigMap';metadata=@{name='cdc-settings';namespace=$ns};data=$settings}
  $null=Docker-Run exec $control mkdir -p /var/local-cdc-keys
  $null=Docker-Run exec $control chown 1654:1654 /var/local-cdc-keys
  New-Resource @{apiVersion='v1';kind='PersistentVolume';metadata=@{name='cdc-keys'};spec=@{capacity=@{storage='64Mi'};accessModes=@('ReadWriteMany');persistentVolumeReclaimPolicy='Retain';storageClassName='';hostPath=@{path='/var/local-cdc-keys';type='Directory'}}}
  New-Resource @{apiVersion='v1';kind='PersistentVolumeClaim';metadata=@{name='cdc-keys';namespace=$ns};spec=@{accessModes=@('ReadWriteMany');resources=@{requests=@{storage='64Mi'}};storageClassName='';volumeName='cdc-keys'}}
  Step 'installing API and Worker'
  Publish-Role 'worker'
  Publish-Role 'api'
  $null=Invoke-LocalCluster rollout status deployment/cdc-worker-fullnet-worker --timeout=115s
  $null=Invoke-LocalCluster rollout status deployment/cdc-api-fullnet-api --timeout=130s
  function Publish-ResidentPorts {
    # rollout status 已成功时旧 Pod 仍可能处于 Terminating，EndpointSlice 也可能尚未收敛。
    $deadline=[datetimeoffset]::UtcNow.AddSeconds(30)
    while($true){
      $residents=@((Invoke-LocalCluster get pods -l app.kubernetes.io/component=api -o json | ConvertFrom-Json).items |
        Where-Object {!$_.metadata.deletionTimestamp -and $_.status.containerStatuses[0].ready})
      $script:residentIds=@($residents | ForEach-Object {$_.metadata.uid})
      if($residentIds.Count -eq 2){
        try {Assert-Endpoints;break}
        catch {if([datetimeoffset]::UtcNow -ge $deadline){throw}}
      }
      if([datetimeoffset]::UtcNow -ge $deadline){throw 'resident count'}
      Start-Sleep -Milliseconds 400
    }
    $proof.residentIds=$residentIds
    foreach($resident in $residents){Assert-NativePod $resident 'Api'}
    $ports=foreach($resident in $residents){Start-PodForward $resident.metadata.name}
    [Console]::WriteLine("resident $ports")
  }

  Publish-ResidentPorts
  function Get-WorkerPods {
    (Invoke-LocalCluster get pods -l app.kubernetes.io/component=worker -o json | ConvertFrom-Json).items
  }
  function Wait-WorkerReplicas($count) {
    $deadline=[datetimeoffset]::UtcNow.AddSeconds(120)
    do {
      $workers=@(Get-WorkerPods)
      $ready=@($workers | Where-Object {!$_.metadata.deletionTimestamp -and $_.status.containerStatuses[0].ready})
      if($workers.Count -eq $count -and $ready.Count -eq $count){return $ready}
      Start-Sleep -Milliseconds 400
    } while([datetimeoffset]::UtcNow -lt $deadline)
    throw "Worker replica count did not converge to $count"
  }
  $windows=0
  $workerOutage=$null
  while($true){
    $command=[Console]::ReadLine()
    if($command -eq 'complete'){break}
    if($command -eq 'worker-down' -and $fixture.replaceWorker -and $windows -eq 4 -and !$workerOutage){
      Save-WorkerDiagnostics 'worker-diagnostics-before-replacement.json'
      $before=@(Get-WorkerPods | ForEach-Object {$_.metadata.uid})
      $started=[datetimeoffset]::UtcNow
      # 只对本轮独享 Deployment 缩容。业务在单副本期间继续走 CDC，随后重新扩回两个副本。
      $null=Invoke-LocalCluster scale deployment/cdc-worker-fullnet-worker --current-replicas=2 --replicas=1
      $survivor=Wait-WorkerReplicas 1
      if($survivor.metadata.uid -cnotin $before){throw 'original Worker did not survive scale-down'}
      $removed=($before | Where-Object {$_ -cne $survivor.metadata.uid}) | Select-Object -First 1
      Assert-Endpoints
      Assert-NativePod $survivor 'Worker'
      $workerOutage=[ordered]@{started=$started;before=$before;survivor=$survivor.metadata.uid;removed=$removed
        singleReady=[datetimeoffset]::UtcNow}
      $proof.workerReplacement=$workerOutage
      Step "one Worker remains: $($workerOutage.survivor); removed $removed"
      [Console]::WriteLine("worker-survivor $($workerOutage.survivor)")
      continue
    }
    if($command -eq 'worker-up' -and $workerOutage -and !$workerOutage.replacement){
      $survivor=Wait-WorkerReplicas 1
      if($survivor.metadata.uid -cne $workerOutage.survivor){throw 'surviving Worker changed'}
      $null=Invoke-LocalCluster scale deployment/cdc-worker-fullnet-worker --current-replicas=1 --replicas=2
      $restored=@(Wait-WorkerReplicas 2)
      $new=@($restored | Where-Object {$_.metadata.uid -cnotin $workerOutage.before})
      if($new.Count -ne 1 -or $workerOutage.survivor -cnotin $restored.metadata.uid){throw 'unexpected Worker replacement'}
      Assert-Endpoints
      Assert-NativePod $new[0] 'Worker'
      $workerOutage.replacement=$new[0].metadata.uid
      $workerOutage.doubleReady=[datetimeoffset]::UtcNow
      Step "replacement Worker ready: $($workerOutage.replacement); survivor retained"
      [Console]::WriteLine("worker-replacement $($workerOutage.replacement)")
      continue
    }
    if($command -cmatch '^shadow (.+)$' -and $fixture.shadowEvents.Count -gt 1){
      $eventType=$Matches[1]
      if($eventType -cnotin $fixture.shadowEvents){throw 'unknown shadow stream'}
      Save-WorkerDiagnostics "worker-diagnostics-window-$windows.json"
      foreach($residentPod in @($forwards.Keys)){Stop-PodForward $residentPod}
      # 仅重配独享 namespace。仍使用单流影子策略，重启订阅者和发布者以读取新配置。
      # 影子切换期间不发业务。先等旧 Worker 退出，避免扩容式滚动发布造成额外连接和后台任务竞争。
      $oldWorkers=@(((Invoke-LocalCluster get pods -l app.kubernetes.io/component=worker -o json | ConvertFrom-Json).items) |
        ForEach-Object {"pod/$($_.metadata.name)"})
      if($oldWorkers.Count -ne 2){throw 'expected two Worker pods before shadow reconfiguration'}
      $null=Invoke-LocalCluster scale deployment/cdc-worker-fullnet-worker --replicas=0
      $null=Invoke-LocalCluster wait @oldWorkers --for=delete --timeout=90s
      $settings['Messaging__ShadowCapture__EventType']=$eventType
      $patch=@{data=$settings} | ConvertTo-Json -Depth 6 -Compress
      $patchPath=Join-Path $r 'shadow-patch.json'
      Set-Content -LiteralPath $patchPath -Value $patch -Encoding utf8NoBOM
      $null=Invoke-LocalCluster patch configmap cdc-settings --type=merge --patch-file $patchPath
      Remove-Item -LiteralPath $patchPath
      $null=Invoke-LocalCluster rollout restart deployment/cdc-api-fullnet-api
      $null=Invoke-LocalCluster rollout status deployment/cdc-api-fullnet-api --timeout=150s
      $null=Invoke-LocalCluster scale deployment/cdc-worker-fullnet-worker --replicas=2
      $null=Invoke-LocalCluster rollout status deployment/cdc-worker-fullnet-worker --timeout=150s
      Step "shadow policy changed to $eventType"
      Publish-ResidentPorts
      continue
    }
    if($command -ne 'open' -or $windows -ge $fixture.shadowEvents.Count){throw 'expected valid window command'}
    $json=& node $renderScript cdc-api $ns "$r/$run-api-values.json"
    if($LASTEXITCODE){throw 'render failed'}
    $pod=($json -join [char]10)|ConvertFrom-Json -AsHashtable -Depth 80
    $podName=$pod.metadata.name
    Step 'creating one-shot pod'
    $timer=[Diagnostics.Stopwatch]::StartNew()
    New-Resource $pod
    $null=Invoke-LocalCluster wait "pod/$podName" --for=condition=Ready --timeout=120s
    $proof.readySeconds=$timer.Elapsed.TotalSeconds
    $again=$json | & kubectl --kubeconfig $kube --context "kind-$run" --namespace $ns create -f - 2>&1
    if(!$LASTEXITCODE -or ($again -join ' ') -notmatch 'AlreadyExists'){throw 'duplicate check failed'}
    $proof.duplicateRejected=$true
    Assert-Endpoints
    $windowPod=Invoke-LocalCluster get pod $podName -o json | ConvertFrom-Json
    $proof.windowUid=$windowPod.metadata.uid
    Assert-NativePod $windowPod 'Api'
    Step "window ready $podName $($proof.windowUid)"
    $port=Start-PodForward $podName
    [Console]::WriteLine("window $port")
    Read-Command 'close'
    Stop-PodForward $podName
    if($timer.Elapsed.TotalSeconds -ge 300){throw 'window expired'}
    $null=Invoke-LocalCluster delete pod $podName --wait=true --timeout=60s
    $proof.removedSeconds=$timer.Elapsed.TotalSeconds
    $proof.removed=$true
    Assert-Endpoints
    if((Invoke-LocalCluster get pod $podName --ignore-not-found -o name)){throw 'pod still present'}
    Step 'window deleted'
    [Console]::WriteLine("closed ok")
    $windows+=1
  }
  if($windows -ne $fixture.shadowEvents.Count){throw 'missing cutover windows'}
  if($fixture.replaceWorker -and !$workerOutage.replacement){throw 'Worker replacement was not verified'}
  $proof.windows=$windows
  Save-WorkerDiagnostics
  if(Compare-Object $inputs (Get-Inputs)){throw 'input drift'}
  $proof.passed=$true
  Step 'all assertions passed'
}catch{
  Step "failed at $($_.InvocationInfo.ScriptLineNumber): $($_.Exception.Message.Replace($fixture.password,'***').Replace($dp,'***'))"
  if($cluster){
    try{
      Step (Invoke-LocalCluster get pods -o wide)
      foreach($pod in (Invoke-LocalCluster get pods -o json|ConvertFrom-Json).items){
        $lines=Invoke-LocalCluster logs $pod.metadata.name --tail=40
        $lines.Replace($fixture.password,'***').Replace($dp,'***') | Set-Content "$r/$($pod.metadata.name).log"
      }
    }catch{Step 'diagnostics unavailable'}
  }
}finally{
  foreach($pod in @($forwards.Keys)){ Stop-PodForward $pod }
  & $kind delete cluster --name $run --kubeconfig $kube
  foreach($id in $attached){$null=Docker-Run network disconnect $network $id}
  if(Docker-Run ps -aq --filter "name=^/$run-redis$" --filter "label=fullnet.cdc=$run"){$null=Docker-Run rm -fv "$run-redis"}
  foreach($img in $images.Values){$null=Docker-Run image rm $img}
  if(Docker-Run network ls -q --filter "label=fullnet.cdc=$run"){$null=Docker-Run network rm $network}
  if((Docker-Run ps -aq --filter "label=io.x-k8s.kind.cluster=$run") -or (Docker-Run ps -aq --filter "label=fullnet.cdc=$run") -or (Docker-Run network ls -q --filter "label=fullnet.cdc=$run")){throw 'resource leak'}
  if(Test-Path -LiteralPath $kube){Remove-Item -LiteralPath $kube}
  $proof.clean=$true
  $proof | ConvertTo-Json -Depth 12 | Set-Content $proofPath
}
if(!$proof.passed){exit 1}
