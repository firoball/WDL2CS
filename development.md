# WDL2CS development

Architecture and parser generation. Usage is described in the [readme](readme.md).

## Architecture

![Architecture](architecture.jpg)

The parser and scanner code is generated through **vccgen**. Any function hooked in the grammar file is strictly provided by a static interface class.
Behind the static layer the actual core of the transpiler is abstracted. These parts are maintained manually and unrelated to the parser generation.

| Folder or file | Content |
| --- | --- |
| `code/Program.cs` | main entry point of the command line application |
| `code/Parser.cs`, `code/Util/Scanner.cs` | generated parser and scanner |
| `code/Static` | static interfaces called by the parser, list of all sections |
| `code/Nodes` | node classes building the parsed script |
| `code/Util` | preprocessor, registry, helper classes |
| `code/Transformer.cs`, `code/Transformers` | generation of the output |

### Main entry point

`Program.Main` in `code/Program.cs` controls a command line run:

1. `ProcessInput()` evaluates the arguments.
2. `SetTransformers()` creates the Transformers for the selected options.
3. `WDLParser.Parse()` processes the input file and executes the Transformers.
4. `ProcessOutput()` writes the results.

The exit code is 0 on success or after showing the help, and 1 on invalid arguments or parsing errors.

### Processing steps

![Workflow](workflow.jpg)

1. The preprocessor merges all referenced WDL files into a single one, discards parts disabled by preprocessor defines and resolves replacement directives.
2. The scanner splits the preprocessed script into tokens.
3. The parser builds a tree of nodes. Linking nodes avoids expensive recursive string concatenation. Each finished top level element is added to `Sections`.
4. After successful parsing, all Transformers are executed one after another on the same data.

### Nodes and sections

A `Node` is either a leaf, which holds the text of a token and its `NodeType` (for example `Skill`, `Number`, `Identifier`), or a container of child nodes. `ToString()` concatenates all leaves, each converted by the currently active `NodeTransformer` according to its type. The conversion therefore happens on output, not during parsing.

The specialised classes represent the elements of a script:

| Class | Represents | Data passed to its transformer |
| --- | --- | --- |
| `Global` | global assignment | name, parameters |
| `Asset` | asset definition (Bmap, Sound, ...) | name, type, file, parameters |
| `Object` | object definition (Wall, Thing, Skill, ...) | name, type, string, properties, initialization flag |
| `Property` | property of an object | name, values, type of the owning object |
| `Action` | action | name, instructions |
| `Instruction` | instruction of an action | command, parameters |

`Global`, `Asset`, `Object` and `Action` implement `ISection` and are collected in `Sections.List`. `Property` and `Instruction` are only reachable through their owners.

Some WDL specifics are already patched while the nodes are built, independent of the output format. Examples are missing `Way` definitions, `Skip` instructions converted to jump markers and brackets added after `If_...` instructions.

### Transformers

A Transformer generates one kind of output from the parsed script, such as source code, custom files or data structures. It consists of two parts.

**The Transformer** is derived from `Transformer` and controls the output:

* `Activate()` assigns the node transformers to the node classes. The assignment is static, so every Transformer has to set all seven of them, using `null` for the ones it does not need.
* `Transform()` iterates over `Sections.List` and calls `section.Transform(target)` for each element.
* `Result` returns the content of `m_result`, for Transformers producing text.

**The node transformers** are derived from the abstract classes in `code/Transformers/base`, one per node class:

| Base class | Assigned to |
| --- | --- |
| `NodeTransformer` | `Node.Transformer` |
| `GlobalTransformer` | `Global.Transformer` |
| `AssetTransformer` | `Asset.Transformer` |
| `ObjectTransformer` | `Object.Transformer` |
| `PropertyTransformer` | `Property.Transformer` |
| `ActionTransformer` | `Action.Transformer` |
| `InstructionTransformer` | `Instruction.Transformer` |

`NodeTransformer` provides one virtual method per `NodeType`, returning the converted text. Methods which are not overridden return the text unchanged.

All others provide a `Transform(object obj, ...)` method, which does nothing unless overridden. `obj` is the target chosen by the Transformer, for example a `StringBuilder` or a data structure. Nested elements are not visited automatically: an object transformer has to call `property.Transform(obj, type)` for its properties, an action transformer has to process its instructions.

#### Available Transformers

| Transformer | Node transformers | Target | Output |
| --- | --- | --- | --- |
| `CSTransformer` | `Transformers/CS` | `StringBuilder` | C# class with all definitions, initialized data set up in `Initialize()` |
| `ListTransformer` | `Transformers/List` | `PropertyList` | properties of all assets and objects except Synonym, String and Skill |

`ListTransformer` does not generate text. Its `List` property provides a nested dictionary, so the data can be processed without depending on transpiler types:

      object type -> object name -> property name -> list of value sets

For assets the properties are `File` and, if present, `Parameters`. The C# command line application prints this structure to the console when called with `-p`.

#### Adding a Transformer

1. Create a class derived from `Transformer`, override `Activate()` and `Transform()`.
2. Create the required node transformers in a new subfolder of `code/Transformers`.
3. Add the Transformer in `SetTransformers()` in `Program.cs`. For a new output format, also add its identifier to `availableFormats`.
4. Handle its output in `ProcessOutput()` in `Program.cs`. Only the `Result` of the first Transformer in the list is written to the output file or console.

When WDL2CS is used as a library, the Transformers are passed to `WDLParser` through its `Transformers` property.

## Parser generation

`code/Parser.cs` and `code/Util/Scanner.cs` are generated by `build/build.py`. It uses [vccgen](https://github.com/firoball/vccgen), which replaces **VCC** from [AtoCC](https://atocc.de), runs on Linux and Windows and needs no manual patching.

The generated files are part of the repository, so this is only required after changes to the grammar, the tokens or the templates.

| Folder | Content |
| --- | --- |
| `build` | build script `build.py`, editor start script `edit.py` and their configuration `build.ini` |
| `vcc` | grammar `parser_vcc.xml` and templates `yacc.ctpl` (parser), `scanner.ctpl` (scanner) |
| `ext/vccgen` | parser generator (git submodule) |
| `kfg` | plain text grammar `parser.txt` |

### Initial setup

* Fetch the submodule:

      git submodule update --init

* Install the requirements of **vccgen** and adjust its `config.ini` if necessary, as described in the [vccgen readme](https://github.com/firoball/vccgen#readme).

### Build

      python3 build/build.py

On Windows use `py build\build.py`.

The script logs the parameters used and the files written. Check the output for reported conflicts.
All input and output files and the location of **vccgen** are set in `build/build.ini`.

### Editing

      python3 build/edit.py

On Windows use `py build\edit.py`.

This opens **vccedit**, the browser editor of **vccgen**, with the grammar and configuration set in `build/build.ini`.

### Making changes

* **Tokens:** regular expressions are defined in the `SCANNER` section of `vcc/parser_vcc.xml`. Their order defines the priority for matches of equal length. The scanner skips whitespaces and commas itself (`IsSeparator`), so the `IGNORE` expression has to include them.
* **Actions:** code for the grammar rules is defined in the `RULES` section of `vcc/parser_vcc.xml`.
* **Grammar rules:** edit `kfg/parser.txt` and keep `vcc/parser_vcc.xml` in line with it using **vccedit**. The build itself only reads the XML file.
* **Generated code:** never edit `Parser.cs` or `Scanner.cs` directly, change the templates instead.

## Legacy: building with AtoCC

Kept for reference only. These steps apply to the repository state up to commit `b316b83`. The current templates do not fit them anymore.

WDL2CS was originally built with the freely available [AtoCC](https://atocc.de) toolchain, which is based on the [TP Lex/Yacc](https://github.com/martok/fpc-tply) compiler.
Workflow was as follows:

![Process](process.jpg)

#### Preparation

* Download and install [AtoCC](https://atocc.de) tool chain. The included tools **kfgEdit** and **VCC** will be used for generation.
* Copy `vcc\yacc.ctpl` to same folder where your **vcc.exe** is located. Make sure to keep a backup of the original file.
* The optimized parser requires some manual patching and recompilation. For easier patching you can add the Notepad++ macro `meta\regex_helpers\regex_npp_macro.xml` to your `shortcuts.xml` (requires **Notepad++**). 
* Install a recent version of [Microsoft Visual Studio](https://visualstudio.microsoft.com/de/downloads/) (Community edition for C#).

#### Workflow

The AtoCC tool chain is pretty limited. With this transpiler getting more and more complex, several manual patches were required to be introduced in the somewhat tedious build process.
Below, a step by step list is provided in order to get a successful compile done.
The transpiler turned out to be very slow, which was a major roadblock. It showed, that the code generator produces very inefficient code. Unfortunately, that part is hardcoded into **VCC**, therefore some more manual patching was introduced. The optimized version processes large chunks of `.wdl` files in some seconds, whereas the non-optimized version takes minutes.

##### Grammar

* Define grammar in `kfg\parser.txt`
* Open **kfgEdit** and load `kfg\parser.txt`.
* Hit **Export Compiler** and save `vcc\parser_vcc.xml`. **VCC** will open automatically.

##### Tokenizer and Generator

* If not open, start **VCC** and load `vcc\parser_vcc.xml`. Make sure compile option for **C#** is set.
* Hit **Create Compiler** and check for any reported conflicts. Don't save any code yet.
* Save `vcc\parser_vcc.xml`.
* Open `vcc\parser_vcc.xml` in text editor of choice.
* Apply any new regular expressions to `vcc\regex.txt`.
* Copy contents of `vcc\regex.txt` to `vcc\parser_vcc.xml` between `<scanner>..</scanner>` tags.
* Save `vcc\parser_vcc.xml` and reload file in **VCC**.
* Hit **Create Compiler** and save generated code to `code\parser.cs`. **VCC** will abort compilation due to a `#warning` pragma. This is intended.

##### Patch optimized transpiler

* Locate _FindToken_ function in `code\parser.cs`.
* Copy all `if (Regex.IsMatch(..){..}` statements into a new file in **Notepad++**. Make sure order remains as generated.
* Run the **WDL2CS** macro (see _preparation_ chapter) and copy the result to clipboard.
* Locate line `#warning Place tList and rList init in MyCompiler(){} (...)` in `code\parser.cs`.
* Replace with previously copied content and save.

**Required for advanced modifications only:**
In case further changes to `code\parser.cs` are required, the updated template file `vcc\yacc.ctpl` has to be modified accordingly and afterwards copied to same folder as `vcc.exe` (admin rights required).
Using this method, manual patching to `parser.cs` after compiling the transpiler core can be kept to the unavoidable minimum.
