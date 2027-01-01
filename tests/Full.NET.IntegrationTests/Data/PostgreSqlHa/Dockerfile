FROM postgres:17-alpine

# 仅供隔离故障演练。Python 环境与数据库驱动均留在测试镜像中。
COPY requirements.txt /tmp/requirements.txt
RUN apk add --no-cache etcd py3-pip py3-psycopg2 py3-yaml py3-psutil py3-click py3-urllib3 py3-dateutil py3-prettytable py3-dnspython \
 && python3 -m venv --system-site-packages /opt/patroni \
 && /opt/patroni/bin/pip install --no-cache-dir --require-hashes --no-deps -r /tmp/requirements.txt \
 && /opt/patroni/bin/pip check

COPY patroni.yml /etc/patroni.yml
USER postgres
WORKDIR /tmp
# 强制终止整个实例，避免正常停机时主动交接领导权。
STOPSIGNAL SIGKILL
