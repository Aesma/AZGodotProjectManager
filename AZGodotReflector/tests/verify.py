import json
import sys
from pathlib import Path

description, config, compiler = sys.argv[1:]
weapon, = json.loads(Path(description).read_text(encoding="utf-8"))
assert weapon["QualifiedName"] == "sample::ReflectorTestWeapon"
members = {member["Name"]: member for member in weapon["Members"]}
branch = "debug_only" if config == "Debug" else "release_only"
frontend = {"MSVC": "msvc_only", "GNU": "gcc_only"}.get(compiler, "clang_only")
assert len(weapon["Members"]) == 5 and set(members) == {
    "health",
    "armor",
    "can_upgrade",
    branch,
    frontend,
}
assert members["health"]["Metadata"] == {"combat.min": "0"}
assert members["health"]["Inspector"] == "Hidden" and not members["health"]["Transient"]
assert members["armor"]["Metadata"] == {"network.replicated": "true"}
assert members["armor"]["Inspector"] == "EditAnywhere"
assert members["can_upgrade"]["Type"] == "bool (int) const"
assert members["can_upgrade"]["Metadata"] == {"network.server": "true"}
