#!/usr/bin/env python3
"""Builds the parser (using vccgen) and the scanner from the configuration and templates set in build.ini."""
import argparse
import configparser
import os
import subprocess
import sys
import warnings
import xml.etree.ElementTree as ET
from pathlib import Path

with warnings.catch_warnings():
    warnings.simplefilter("ignore", DeprecationWarning)
    try:
        from re import _parser as regex_parser  # Python 3.11 and newer
    except ImportError:
        import sre_parse as regex_parser

CONFIG = Path(__file__).resolve().parent / "build.ini"
ASCII = frozenset(map(chr, range(128)))
DIGITS = frozenset("0123456789")
SPACES = frozenset(" \t\n\r\f\v")
WORD = DIGITS | frozenset("_ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz")
CATEGORIES = {
    "CATEGORY_DIGIT": DIGITS, "CATEGORY_NOT_DIGIT": ASCII - DIGITS,
    "CATEGORY_SPACE": SPACES, "CATEGORY_NOT_SPACE": ASCII - SPACES,
    "CATEGORY_WORD": WORD, "CATEGORY_NOT_WORD": ASCII - WORD,
}


def class_characters(items):
    characters, negate = set(), False
    for operation, value in items:
        kind = str(operation)
        if kind == "NEGATE":
            negate = True
        elif kind == "LITERAL":
            characters.add(chr(value))
        elif kind == "RANGE":
            characters.update(map(chr, range(value[0], value[1] + 1)))
        elif kind == "CATEGORY":
            characters.update(CATEGORIES[str(value)])
        else:
            raise ValueError(f"unsupported class element {kind}")
    return ASCII - characters if negate else characters


def first_characters(sequence):
    """Returns the characters a match can start with and whether the sequence can match nothing."""
    result = set()
    for operation, value in sequence:
        kind = str(operation)
        optional = False
        if kind == "LITERAL":
            result.add(chr(value))
        elif kind == "NOT_LITERAL":
            result |= ASCII - {chr(value)}
        elif kind == "ANY":
            result |= ASCII - {"\n"}
        elif kind == "IN":
            result |= class_characters(value)
        elif kind == "SUBPATTERN":
            if value[1] or value[2]:
                raise ValueError("inline options are not supported")
            characters, optional = first_characters(value[3])
            result |= characters
        elif kind == "BRANCH":
            for branch in value[1]:
                characters, empty = first_characters(branch)
                result |= characters
                optional = optional or empty
        elif kind in ("MAX_REPEAT", "MIN_REPEAT"):
            minimum, _, repeated = value
            characters, empty = first_characters(repeated)
            result |= characters
            optional = empty or minimum == 0
        elif kind in ("AT", "ASSERT", "ASSERT_NOT"):
            # conditions consume nothing; ignoring them can only add characters
            optional = True
        else:
            raise ValueError(f"unsupported construct {kind}")
        if not optional:
            return result, False
    return result, True


def start_characters(regex):
    """Characters a match of regex can start with, or None if it can match nothing."""
    parsed = regex_parser.parse(regex)
    if parsed.state.flags & ~regex_parser.SRE_FLAG_UNICODE:
        raise ValueError("inline options are not supported")
    characters, empty = first_characters(parsed)
    return None if empty else "".join(sorted(characters & ASCII))


def csharp_string(text):
    escapes = {"\\": "\\\\", '"': '\\"', "\t": "\\t", "\n": "\\n", "\r": "\\r"}
    return "".join(escapes.get(c, c if " " <= c <= "~" else f"\\u{ord(c):04x}") for c in text)


def scanner_source(configuration_path, template_path):
    tokens, starts = [], []
    for element in ET.parse(configuration_path).getroot().find("SCANNER"):
        token, regex = element.get("token"), element.get("value")
        name = "t_ignore" if token == "IGNORE" else f"t_{token}"
        tokens.append(f"            tList.Add({name});")
        tokens.append(f'            rList.Add(new Regex("{csharp_string(chr(92) + "G(" + regex + ")")}"));')
        try:
            characters = start_characters(regex)
        except Exception as error:
            sys.exit(f"token {token}: cannot derive start characters of '{regex}': {error}")
        # tokens without an entry are always tried
        if characters is not None:
            starts.append(f'                {{ {name}, "{csharp_string(characters)}" }},')

    with open(template_path, encoding="latin-1", newline="") as file:
        template = file.read()
    newline = "\r\n" if "\r\n" in template else "\n"
    parts = template.split("%%")
    if len(parts) != 3:
        sys.exit(f"{template_path}: expected 2 '%%' lines, found {len(parts) - 1}")
    return parts[0] + newline.join(tokens) + parts[1] + newline.join(starts) + parts[2]


def relative(path):
    """path relative to the current folder, or unchanged if there is no relative form."""
    try:
        return os.path.relpath(path)
    except ValueError:  # different drive on Windows
        return str(path)


def read_config(path):
    config = configparser.ConfigParser()
    if not config.read(path):
        sys.exit(f"config file not found: {path}")
    return config


def configured_path(config, section, key):
    """A path from the config file; relative paths start at the folder of that file."""
    value = config.get(section, key, fallback="")
    if not value:
        sys.exit(f"{CONFIG.name}: [{section}] {key} is not set")
    return (CONFIG.parent / value).resolve()


def vccgen_script(config):
    """Returns vccgen.py, cloning the configured repository first if necessary."""
    directory = configured_path(config, "vccgen", "directory")
    section = config["vccgen"]
    repository, ref = section.get("repository", ""), section.get("ref", "")
    if repository:
        if not directory.exists():
            subprocess.run(["git", "clone", repository, str(directory)], check=True)
        if ref:
            subprocess.run(["git", "-C", str(directory), "checkout", "--quiet", ref], check=True)
    script = directory / "vccgen.py"
    if not script.exists():
        sys.exit(f"vccgen not found: {script} (see {CONFIG.name})")
    return script


def main():
    argparse.ArgumentParser(description=__doc__).parse_args()
    config = read_config(CONFIG)
    configuration = configured_path(config, "input", "configuration")
    parser_template = configured_path(config, "input", "parser_template")
    scanner_template = configured_path(config, "input", "scanner_template")
    parser_output = configured_path(config, "output", "parser")
    scanner_output = configured_path(config, "output", "scanner")

    scanner = scanner_source(configuration, scanner_template)
    vccgen = vccgen_script(config)
    options = ["--no-default-scanner"]
    print(f"build.py: configuration={relative(configuration)}, parser_template={relative(parser_template)}, "
          f"scanner_template={relative(scanner_template)}, vccgen={relative(vccgen)}, "
          f"options={' '.join(options)}", flush=True)
    command = [sys.executable, str(vccgen), str(configuration), str(parser_template), str(parser_output), *options]
    if subprocess.run(command).returncode != 0:
        sys.exit("parser generation failed")
    with open(scanner_output, "w", encoding="latin-1", newline="") as file:
        file.write(scanner)
    print(f"build.py: written {relative(parser_output)}, {relative(scanner_output)}")


if __name__ == "__main__":
    main()
