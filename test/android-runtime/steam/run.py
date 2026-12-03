"""Replay managed Steam state transitions with local transport and UI substitutes."""
from pathlib import Path
from shutil import copyfile
from tempfile import TemporaryDirectory
import subprocess

fixtures = Path(__file__).resolve().parent
source = Path("src/mods/Rain-Meadow-1.16.3/Online/Steam/ManagedSteamGameplay.cs").read_text()
start = source.index("    public override void JoinLobby(")
end = source.index("    private sealed class ManagedPlayerId", start)
with TemporaryDirectory() as directory:
    work = Path(directory)
    for name in ("Checks.csproj", "Program.cs"):
        copyfile(fixtures / name, work / name)
    (work / "Production.cs").write_text(
        "using System.Diagnostics;\nusing SteamMatchmaking = Matchmaking;\n"
        + "partial class ManagedSteamGameplay\n{\n" + source[start:end] + "}\n"
    )
    subprocess.run(["dotnet", "run", "--project", str(work / "Checks.csproj")], check=True)
