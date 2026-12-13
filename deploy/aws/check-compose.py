"""Offline check of the Mystats cloud Compose model. No server or personal .env needed."""
import argparse
import base64
import hashlib
import json
import os
from pathlib import Path
import re
import secrets
import subprocess
import sys
import tempfile
from urllib.parse import urlsplit


def render(repo, temp):
    # Only the variables necessary to find Docker and its CLI plugin are inherited.
    keys = ("PATH", "SYSTEMROOT", "WINDIR", "COMSPEC", "PROGRAMFILES",
            "PROGRAMFILES(X86)", "PROGRAMDATA", "PATHEXT", "TMP", "TEMP")
    env = {k: os.environ[k] for k in keys if k in os.environ}
    env.update(
        HOME=temp, USERPROFILE=temp, DOCKER_CONFIG=temp, COMPOSE_DISABLE_ENV_FILE="1",
        MYSTATS_MONGO_USER="root-test", MYSTATS_DATABASE="mystats",
        MYSTATS_MCP_HOST="mcp.example.com", AWS_REGION="sa-east-1", TZ="America/Sao_Paulo",
        MYSTATS_SETTINGS_FILE="/opt/mystats/config/settings.json",
        MYSTATS_MCP_TOKEN_SHA256=hashlib.sha256(secrets.token_bytes(32)).hexdigest(),
        MYSTATS_DATA_KEY=base64.b64encode(secrets.token_bytes(32)).decode("ascii"),
    )
    for role in ("", "MCP_", "WORKER_", "APP_"):
        env["MYSTATS_" + role + "MONGO_PASSWORD"] = secrets.token_urlsafe(32)
    blank = Path(temp) / "synthetic.env"
    blank.touch()
    command = ["docker", "compose", "--env-file", str(blank)]
    for name in COMPOSE_FILES:
        command.extend(["-f", name + ".yaml"])
    command.extend(["config", "--format", "json"])
    result = subprocess.run(command, cwd=repo, env=env, stdin=subprocess.DEVNULL,
                            capture_output=True, timeout=45)
    if result.returncode:
        raise RuntimeError("Falha ao calcular a configuração. Verifique o Docker Compose e os quatro YAML.")
    model = json.loads(result.stdout)
    if (model["networks"]["edge"].get("internal") is not True or
            model["networks"]["default"]["driver_opts"].get("com.docker.network.bridge.name") != "br-mystats"):
        raise RuntimeError("Unexpected Docker network configuration")
    return model["services"], env


COMPOSE_FILES = ("compose", "compose.mcp", "compose.worker", "compose.cloud")

# A required variable inside another one's default, as in ${A:-${B:?}}: the Compose of Ubuntu 24.04 (2.40) evaluates the
# default even when A is set, so it stops whenever B is unset. Newer Compose versions accept it, so only the text shows it.
NESTED_REQUIRED = re.compile(r"\$\{\w+:?[-+][^}]*\$\{\w+:?\?")


def nested_required(repo):
    errors = []
    for name in COMPOSE_FILES:
        lines = (repo / (name + ".yaml")).read_text(encoding="utf-8").splitlines()
        if any(NESTED_REQUIRED.search(line) for line in lines if not line.lstrip().startswith("#")):
            errors.append("Variável obrigatória dentro do valor padrão de outra em " + name +
                          ".yaml (o Compose 2.40 recusa)")
    return errors


def check(services, env):
    errors, notes = [], []

    def require(condition, message):
        if not condition:
            errors.append(message)

    def ports(name):
        return {(p.get("host_ip") or "*", int(p["published"]), int(p["target"]),
                 p.get("protocol", "tcp")) for p in services[name].get("ports", [])}

    require(set(services) == {"mongo", "mcp", "worker", "caddy"}, "Revisar a lista de serviços")
    require(services["mcp"].get("networks", {}).keys() == {"default", "edge"},
            "Redes privadas do MCP")
    require(ports("mongo") == {("127.0.0.1", 27017, 27017, "tcp")}, "Publicação do MongoDB")
    require(ports("mcp") in (set(), {("127.0.0.1", 8080, 8080, "tcp")}), "Publicação do MCP")
    require(ports("caddy") == {("*", p, p, "tcp") for p in (80, 443)}, "Publicação do Caddy")
    require(not ports("worker"), "Publicação de portas no worker")
    proxy = services["caddy"]["networks"]
    require(set(proxy) == {"edge", "public"} and "edge" not in services["mongo"].get("networks", {}),
            "Isolamento entre o Caddy e o banco")
    mcp = services["mcp"]["environment"]
    require(mcp.get("MYSTATS_MCP_TRUST_PROXY") == "true" and
            mcp.get("MYSTATS_MCP_TRUSTED_PROXIES") == proxy["edge"]["ipv4_address"],
            "Endereço de proxy confiável")
    require(services["worker"]["environment"].get("MYSTATS_VAULT") == "aws", "Cofre do worker")
    require(any(v["target"] == "/config/settings.json" and v.get("read_only")
                for v in services["worker"].get("volumes", [])), "Configuração do worker somente leitura")
    require(any(v["target"] == "/data/db" and v["type"] == "bind" and
                v["source"].replace("\\", "/").endswith("/data/mongo")
                for v in services["mongo"]["volumes"]), "Volume de dados separado")
    for role, host in (("mcp", "mongo"), ("worker", "127.0.0.1")):
        url = urlsplit(services[role]["environment"]["MYSTATS_MONGO_URI"])
        require(url.username == "mystats-" + role and url.hostname == host and
                url.password == env["MYSTATS_" + role.upper() + "_MONGO_PASSWORD"],
                "Identidade do MongoDB para " + role)
    for name, service in services.items():
        if name in ("mcp", "worker", "caddy"):
            require(service.get("read_only") and "ALL" in service.get("cap_drop", [])
                    and "no-new-privileges:true" in service.get("security_opt", []),
                    "Isolamento de " + name)
        if name in ("mongo", "caddy"):
            require(re.search(r"@sha256:[a-f0-9]{64}$", service["image"]), "Digest de " + name)
        require(not service.get("privileged"), "Contêiner privilegiado em " + name)
        require(not any("docker.sock" in str(v) for v in service.get("volumes", [])),
                "Socket do Docker em " + name)
        if service.get("network_mode") == "host":
            require(name == "worker", "Rede do host em " + name)
            notes.append(name + " usa a rede do host. Confira o acesso à identidade da EC2.")
        limits = service.get("deploy", {}).get("resources", {}).get("limits", {})
        missing = [label for label, key, other in (("CPU", "cpus", "cpus"), ("memória", "mem_limit", "memory"),
                                                   ("processos", "pids_limit", "pids"))
                   if not service.get(key) and not limits.get(other)]
        if missing:
            errors.append(name + " sem limite explícito de " + ", ".join(missing))
    if any(k.endswith("_MONGO_PASSWORD") for k in services["mongo"]["environment"]):
        errors.append("O MongoDB mantém senhas de serviços no ambiente do contêiner.")
    return errors, notes


def main():
    parser = argparse.ArgumentParser(description="Confere a composição AWS do Mystats com dados fictícios.")
    parser.add_argument("repo", type=Path, nargs="?", default=Path(__file__).resolve().parents[2])
    args = parser.parse_args()
    try:
        with tempfile.TemporaryDirectory() as temp:
            errors, notes = check(*render(args.repo.resolve(), temp))
            errors += nested_required(args.repo.resolve())
    except (OSError, KeyError, ValueError, RuntimeError, subprocess.TimeoutExpired, TypeError) as exc:
        print("Não foi possível verificar o modelo. Confira a pasta do Mystats e o Docker Compose.",
              type(exc).__name__, file=sys.stderr)
        return 2
    for item in errors:
        print("FALHA -", item)
    for item in notes:
        print("ATENÇÃO -", item)
    print(f"Composição declarada com {len(errors)} divergência(s) e {len(notes)} aviso(s).")
    print("Esta verificação não inicia serviços nem testa permissões reais da AWS, MongoDB ou Tailscale.")
    return int(bool(errors))


if __name__ == "__main__":
    sys.exit(main())
