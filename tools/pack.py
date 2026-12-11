#!/usr/bin/env python3
# Usage: tools/pack.py [--clean]
#
# The Python twin of tools/pack.sh, for any OS with Python 3; keep the three in step.
# Packs FluxorViewer.Middleware, FluxorViewer.Protocol and the Viewer as the fluxor-viewer tool into
# artifacts/packages/, the local feed (PK-3, PK-4).
# All three get one -dev.<UTC timestamp> suffix, computed once here so Middleware's dependency names the Protocol
# package packed beside it, and so a re-pack is a new version the NuGet cache can't serve stale.
# --clean packs plain VersionPrefix (src/Directory.Build.props) instead.
import subprocess
import sys
from datetime import datetime, timezone
from pathlib import Path


def main(args: list[str]) -> int:
    root = Path(__file__).resolve().parent.parent

    if not args:
        version_arg = f"-p:VersionSuffix=dev.{datetime.now(timezone.utc):%Y%m%d%H%M%S}"
    elif args == ["--clean"]:
        version_arg = "-p:CleanVersion=true"
    else:
        print(f'tools/pack.py takes no argument or --clean, not "{" ".join(args)}".', file=sys.stderr)
        return 2

    return subprocess.run(
        ["dotnet", "pack", str(root / "FluxorViewer.sln"), "--configuration", "Release", version_arg]
    ).returncode


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
