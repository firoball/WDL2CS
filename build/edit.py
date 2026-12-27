#!/usr/bin/env python3
"""Opens vccedit (part of vccgen) with the grammar and configuration set in build.ini.

Further options, e.g. --port or --no-browser, are passed on to vccedit.
"""
import subprocess
import sys

sys.dont_write_bytecode = True  # no __pycache__ in the repository

from build import CONFIG, configured_path, read_config, vccgen_script


def main():
    config = read_config(CONFIG)
    grammar = configured_path(config, "input", "grammar")
    configuration = configured_path(config, "input", "configuration")
    editor = vccgen_script(config).with_name("vccedit.py")
    if not editor.exists():
        sys.exit(f"vccedit not found: {editor} (update vccgen)")
    command = [sys.executable, str(editor), str(grammar), str(configuration), *sys.argv[1:]]
    try:
        sys.exit(subprocess.run(command).returncode)
    except KeyboardInterrupt:
        pass


if __name__ == "__main__":
    main()
