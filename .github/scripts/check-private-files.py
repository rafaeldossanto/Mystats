"""Check the Git index, including force-added files, without reading their contents."""
from pathlib import PurePosixPath
import subprocess
import sys

paths = subprocess.check_output(["git", "ls-files", "-z"]).decode("utf-8").split("\0")
for path in filter(None, paths):
    file = PurePosixPath(path.lower())
    name = file.name
    if name == ".env.example":
        continue
    if ("dump" in file.parts or name in {"settings.json", ".env"} or name.startswith(".env.")
            or file.match("appsettings.*.local.json")
            or name.endswith((".bson", ".bson.gz", ".archive", ".archive.gz", ".key", ".pem", ".pfx", ".p12", ".kdbx"))):
        sys.exit("Sensitive configuration, backup or key file in the Git index. Remove it before publishing.")
