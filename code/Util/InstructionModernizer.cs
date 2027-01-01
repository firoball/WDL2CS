using System;
using System.Collections.Generic;

namespace WDL2CS
{
    [Flags]
    enum ModernizeOptions
    {
        None = 0,
        /// <summary>Skip becomes goto with a jump label.</summary>
        SkipToGoto = 1,
        /// <summary>Encloses the instructions guarded by IF_* and ELSE in braces.</summary>
        Blocks = 2,
        /// <summary>IF_* becomes if (condition) with a block. IF_EQUAL and IF_NEQUAL on targets are kept.</summary>
        Conditions = 4,
        /// <summary>ADD, SUB, ADDT and SUBT become RULE.</summary>
        Arithmetic = 8,
        /// <summary>Keeps jump labels reachable for goto (required for C#).</summary>
        BlockSafeJumps = 16,

        Tidy = SkipToGoto | Conditions | Arithmetic
    }

    /// <summary>Converts old WDL instructions of an action into newer syntax.</summary>
    static class InstructionModernizer
    {
        /// <summary>Returns a converted copy of the instructions. The source is not modified.</summary>
        public static List<Instruction> Modernize(string actionName, IReadOnlyList<Instruction> source, ModernizeOptions options)
        {
            List<Instruction> instructions = source == null ? new List<Instruction>() : new List<Instruction>(source);

            //an ELSE apart from its IF_* cannot be expressed with blocks, keep the IF_* form in this case
            if ((options & ModernizeOptions.Conditions) != 0 && HasDetachedElse(instructions))
            {
                Console.WriteLine("(W) ACTION IF_ instructions kept due to detached ELSE in " + actionName);
                options &= ~ModernizeOptions.Conditions;
            }

            ProcessStructure(actionName, instructions, options);

            if ((options & ModernizeOptions.BlockSafeJumps) != 0)
                FlattenJumpTargets(instructions);

            if ((options & (ModernizeOptions.Conditions | ModernizeOptions.Arithmetic)) != 0)
                RewriteCommands(instructions, options);

            return instructions;
        }

        /// <summary>Comparison performed by an IF_* instruction, null for other instructions.</summary>
        public static Node Condition(Instruction instruction)
        {
            string op = ConditionOperator(instruction);
            List<Node> parameters = instruction.Parameters;
            if (op == null || parameters.Count < LabelIndex(instruction))
                return null;

            Node left = parameters[0];
            Node right;
            if (IsCommand(instruction, "if_max"))
                right = Limit(left, "max");
            else if (IsCommand(instruction, "if_min"))
                right = Limit(left, "min");
            else
                right = parameters[1];

            //C# compares actor targets by Equals
            if ((IsCommand(instruction, "if_equal") || IsCommand(instruction, "if_nequal")) && Util.HasProperty(left, "target"))
            {
                Node equals = new Node(left, new Node(".Equals(", NodeType.Operator), new Node(right, new Node(")")));
                return IsCommand(instruction, "if_equal") ? equals : new Node(new Node("!"), equals);
            }

            return new Node(left, new Node(op, NodeType.Operator), right);
        }

        /// <summary>Reference to the MIN or MAX border value of a skill.</summary>
        public static Node Limit(Node value, string limit)
        {
            Node target = value;
            if (value.NodeType == NodeType.Container)
            {
                List<Node> children = value.Children;
                if ((children.Count > 1) && (children[children.Count - 1].NodeType == NodeType.Property))
                    target = new Node(children.GetRange(0, children.Count - 1));
            }
            return new Node(target, new Node(limit, NodeType.Property));
        }

        /// <summary>The value of the TIME_CORR skill.</summary>
        public static Node TimeCorrection()
        {
            return Util.UpdateSkill(new Node("time_corr", NodeType.Skill));
        }

        private static bool IsCommand(Instruction instruction, string command)
        {
            return instruction.Command.Equals(command, StringComparison.OrdinalIgnoreCase);
        }

        private static bool IsOldIf(Instruction instruction)
        {
            return instruction.Command.StartsWith("If_", StringComparison.OrdinalIgnoreCase);
        }

        //parameter index of the optional jump label of an IF_* instruction
        private static int LabelIndex(Instruction instruction)
        {
            return (IsCommand(instruction, "if_max") || IsCommand(instruction, "if_min")) ? 1 : 2;
        }

        private static bool HasJumpLabel(Instruction instruction)
        {
            return instruction.Parameters.Count > LabelIndex(instruction);
        }

        private static bool CanConvert(Instruction instruction)
        {
            int label = LabelIndex(instruction);
            List<Node> parameters = instruction.Parameters;

            if (parameters.Count < label || ConditionOperator(instruction) == null)
                return false;
            if (parameters.Count > label && parameters[label].NodeType == NodeType.Number)
                return false;
            //targets are no numeric values
            if ((IsCommand(instruction, "if_equal") || IsCommand(instruction, "if_nequal")) && Util.HasProperty(parameters[0], "target"))
                return false;

            return true;
        }

        private static string ConditionOperator(Instruction instruction)
        {
            switch (instruction.Command.ToLower())
            {
                case "if_above": return " > ";
                case "if_below": return " < ";
                case "if_equal": return " == ";
                case "if_nequal": return " != ";
                case "if_max": return " >= ";
                case "if_min": return " <= ";
                default: return null;
            }
        }

        private static bool HasDetachedElse(List<Instruction> instructions)
        {
            List<Instruction> code = instructions.FindAll(x => x.CommandType != NodeType.GotoLabel);
            for (int i = 0; i < code.Count; i++)
            {
                if (!IsCommand(code[i], "else") || (i < code.Count - 1 && IsCommand(code[i + 1], "{")))
                    continue;

                bool followsBlock = i > 0 && IsCommand(code[i - 1], "}");
                bool followsGuarded = i > 1 && IsOldIf(code[i - 2]) && !HasJumpLabel(code[i - 2]);
                if (!followsBlock && !followsGuarded)
                    return true;
            }
            return false;
        }

        //resolves Skip and inserts braces; must run while the IF_* commands are still unchanged
        private static void ProcessStructure(string actionName, List<Instruction> instructions, ModernizeOptions options)
        {
            bool blockSafe = (options & ModernizeOptions.BlockSafeJumps) != 0;
            bool skipToGoto = (options & ModernizeOptions.SkipToGoto) != 0;
            bool blocks = (options & ModernizeOptions.Blocks) != 0;
            bool conditions = (options & ModernizeOptions.Conditions) != 0;

            Dictionary<int, List<Instruction>> inserts = new Dictionary<int, List<Instruction>>();

            //iterate through instruction list from end, so that new instructions can be inserted directly
            for (int i = instructions.Count - 1; i >= 0; i--)
            {
                //C# does not allow jumpin at end of { } block - move label after block
                //this check must take place before the later checks as these might get triggered by error due to goto marker naming
                if (instructions[i].CommandType == NodeType.GotoLabel)
                {
                    if (blockSafe)
                    {
                        int m = i;
                        while ((m < instructions.Count - 1) && (instructions[m + 1].Command[0] == '}'))
                        {
                            m++;
                        }
                        if (m > i)
                        {
                            Console.WriteLine("(I) ACTION jump marker moved after closing bracket");
                            instructions.Insert(m + 1, instructions[i]);
                            instructions.RemoveAt(i);
                        }
                    }
                }

                //Transform "Skip" to "goto" and jump marker
                else if (instructions[i].Command.StartsWith("Skip", StringComparison.OrdinalIgnoreCase))
                {
                    if (skipToGoto)
                        ConvertSkip(actionName, instructions, i, inserts, blockSafe);
                }

                //add brackets for "If_..." instructions, since these are transformed to bare "if"
                else if (
                    (
                        IsOldIf(instructions[i]) &&
                        //don't do this in case a jump label is supplied - no brackets needed
                        !HasJumpLabel(instructions[i]) && (instructions[i].Parameters.Count > 0) &&
                        (blocks || (conditions && CanConvert(instructions[i])))
                    ) ||
                    (
                        (blocks || conditions) &&
                        instructions[i].Command.StartsWith("Else", StringComparison.OrdinalIgnoreCase) &&
                        (i < instructions.Count - 1) && (instructions[i + 1].Command[0] != '{')
                    )
                )
                {
                    if (i < instructions.Count - 1)
                    {
                        //check for nested "if" blocks and advance instruction counter for closing bracket accordingly
                        int j = CountInstructionGroup(instructions, i + 1);
                        instructions.Insert(j, new Instruction(new Node("}"), false));
                        instructions.Insert(i + 1, new Instruction(new Node("{"), false));
                    }
                    else
                    {
                        //in case no instruction follows after if_*, remove instruction
                        Console.WriteLine("(W) ACTION remove incomplete statement in " + actionName + ": " + instructions[i].Command);
                        instructions.RemoveAt(i);
                    }
                }

                //check if any buffered instructions need to be inserted at current position
                if (inserts.TryGetValue(i, out List<Instruction> markers))
                {
                    instructions.InsertRange(i, markers);
                }
            }
        }

        private static void ConvertSkip(string actionName, List<Instruction> instructions, int i, Dictionary<int, List<Instruction>> inserts, bool blockSafe)
        {
            Instruction skip = instructions[i];
            if (skip.Parameters.Count == 0)
            {
                Console.WriteLine("(W) ACTION remove incomplete statement in " + actionName + ": " + skip.Command);
                instructions.RemoveAt(i);
                return;
            }

            //special case: skip is used like goto with label instead of number
            if (!Int32.TryParse(skip.Parameters[0].Data, out int num))
            {
                instructions[i] = CreateGoto(skip.Parameters[0], skip.Count);
                return;
            }

            //standard case: Skip comes with number of lines to skip as parameter
            int index = FindIndex(actionName, instructions, i, num, blockSafe);
            if (index < 0)
            {
                //Skip tries to jump outside instruction list - throw warning and remove instruction
                Console.WriteLine("(W) ACTION remove invalid statement in " + actionName + ": " + skip.Command + " " + skip.Parameters[0]);
                instructions.RemoveAt(i);
                return;
            }

            string label = "skip" + i + "to" + index;
            instructions[i] = CreateGoto(new Node(label, NodeType.Identifier), skip.Count);
            Instruction marker = CreateLabel(label);
            //instruction needs to be inserted above current one. Buffer and insert later
            //otherwise iteration can break on direct insertion
            if (index < i)
            {
                if (!inserts.TryGetValue(index, out List<Instruction> markers))
                {
                    markers = new List<Instruction>();
                    inserts.Add(index, markers);
                }
                markers.Add(marker);
            }
            else
            {
                instructions.Insert(index, marker);
            }
        }

        private static Instruction CreateLabel(string name)
        {
            return new Instruction(new Node(name, NodeType.GotoLabel), false);
        }

        private static Instruction CreateGoto(Node label, bool count)
        {
            return new Instruction(new Node("goto", NodeType.Reserved), label, count);
        }

        private static int FindIndex(string actionName, List<Instruction> instructions, int startIndex, int count, bool blockSafe)
        {
            int progress = 0;
            int i = startIndex;

            while (progress != count)
            {
                i += Math.Sign(count);

                //something is very wrong here -abort
                if (i >= instructions.Count || i < 0)
                    return -1;

                if (instructions[i].Count)
                    progress += Math.Sign(count);
            }

            if (count > 0)
            {
                //correct index by one for positive skips only
                if (!instructions[i].Command.StartsWith("If", StringComparison.OrdinalIgnoreCase))
                {
                    i++;
                }
                else if (blockSafe && !IsOldIf(instructions[i]))
                {
                    //code tries to jump into if block - C# does not allow this; at least make file compilable by moving marker up
                    Console.WriteLine("(W) ACTION patch invalid jump marker after " + actionName + ": " + instructions[i].Command + " " + instructions[i].Parameters[0]);
                }
                else
                {
                    i++;
                    if (i < instructions.Count && IsCommand(instructions[i], "{"))
                        i++;
                }

                //make sure marker is not placed before closing bracket, but moved after
                while ((i < instructions.Count) && instructions[i].Command.StartsWith("}"))
                    i++;
            }

            return i;
        }

        //identify nested "IF_" instructions and test for opening brackets
        //brackets are guaranteed to have been added already due to traversing instruction list backwards
        //returns the position following the group starting at pos
        private static int CountInstructionGroup(List<Instruction> instructions, int pos)
        {
            //jump markers belong to the following instruction
            while (pos < instructions.Count - 1 && instructions[pos].CommandType == NodeType.GotoLabel)
                pos++;

            Instruction first = instructions[pos];
            bool blockFollows = pos < instructions.Count - 1 && IsCommand(instructions[pos + 1], "{");

            if (IsCommand(first, "{"))
                return FindBlockEnd(instructions, pos);
            if (blockFollows && (IsOldIf(first) || IsCommand(first, "if") || IsCommand(first, "while") || IsCommand(first, "else")))
                return FindBlockEnd(instructions, pos + 1);
            if (IsOldIf(first) && !HasJumpLabel(first) && pos < instructions.Count - 1)
                return CountInstructionGroup(instructions, pos + 1);

            return pos + 1;
        }

        //C# cannot jump into a block: IF_* blocks containing a jump label are replaced by gotos
        //IF_x a, b; label: X; becomes if (a x b) { goto label; } goto endif; label: X; endif:
        private static void FlattenJumpTargets(List<Instruction> instructions)
        {
            //inner blocks have higher indices and are processed first
            for (int i = instructions.Count - 2; i >= 0; i--)
            {
                Instruction instruction = instructions[i];
                if (!IsOldIf(instruction) || instruction.Parameters.Count != LabelIndex(instruction) || !IsCommand(instructions[i + 1], "{"))
                    continue;

                int end = FindBlockEnd(instructions, i + 1) - 1; //closing bracket
                List<Instruction> body = instructions.GetRange(i + 2, end - i - 2);
                if (Condition(instruction) == null || !body.Exists(x => x.CommandType == NodeType.GotoLabel))
                    continue;

                //the condition jumps to the start of the block, use the label located there if present
                bool labelled = body[0].CommandType == NodeType.GotoLabel;
                string bodyLabel = labelled ? body[0].Command : "body_" + i;
                if (!labelled)
                    body.Insert(0, CreateLabel(bodyLabel));

                //an ELSE block keeps its braces and is placed where the failed condition continues
                List<Instruction> elseBlock = new List<Instruction>();
                int next = end + 1;
                if (end + 2 < instructions.Count && IsCommand(instructions[end + 1], "else") && IsCommand(instructions[end + 2], "{"))
                {
                    next = FindBlockEnd(instructions, end + 2);
                    elseBlock = instructions.GetRange(end + 2, next - end - 2);
                }

                string endLabel = "endif_" + i;
                List<Instruction> flat = new List<Instruction>
                {
                    CreateIf(instruction),
                    new Instruction(new Node("{"), false),
                    CreateGoto(new Node(bodyLabel, NodeType.Identifier), false),
                    new Instruction(new Node("}"), false)
                };
                flat.AddRange(elseBlock);
                flat.Add(CreateGoto(new Node(endLabel, NodeType.Identifier), false));
                flat.AddRange(body);
                flat.Add(CreateLabel(endLabel));

                instructions.RemoveRange(i, next - i);
                instructions.InsertRange(i, flat);
            }
        }

        //position following the bracket which closes the block opened at pos
        private static int FindBlockEnd(List<Instruction> instructions, int pos)
        {
            int depth = 0;
            for (int i = pos; i < instructions.Count; i++)
            {
                if (IsCommand(instructions[i], "{"))
                    depth++;
                else if (IsCommand(instructions[i], "}") && --depth == 0)
                    return i + 1;
            }
            return instructions.Count;
        }

        private static void RewriteCommands(List<Instruction> instructions, ModernizeOptions options)
        {
            for (int i = instructions.Count - 1; i >= 0; i--)
            {
                Instruction instruction = instructions[i];

                if ((options & ModernizeOptions.Conditions) != 0 && IsOldIf(instruction) && CanConvert(instruction))
                {
                    bool jump = HasJumpLabel(instruction);
                    instructions[i] = CreateIf(instruction);
                    if (jump)
                    {
                        instructions.InsertRange(i + 1, new[]
                        {
                            new Instruction(new Node("{"), false),
                            CreateGoto(instruction.Parameters[LabelIndex(instruction)], false),
                            new Instruction(new Node("}"), false)
                        });
                    }
                }
                else if ((options & ModernizeOptions.Arithmetic) != 0 && instruction.Parameters.Count == 2)
                {
                    Node target = instruction.Parameters[0];
                    Node value = instruction.Parameters[1];
                    switch (instruction.Command.ToLower())
                    {
                        case "add":
                            instructions[i] = CreateRule(target, " += ", value, instruction.Count);
                            break;

                        case "sub":
                            instructions[i] = CreateRule(target, " -= ", value, instruction.Count);
                            break;

                        case "addt":
                            instructions[i] = CreateRule(target, " += ", TimeCorrected(value), instruction.Count);
                            break;

                        case "subt":
                            instructions[i] = CreateRule(target, " -= ", TimeCorrected(value), instruction.Count);
                            break;
                    }
                }
            }
        }

        private static Instruction CreateIf(Instruction instruction)
        {
            Node parameter = new Node(new Node("("), Condition(instruction), new Node(")"));

            return new Instruction(new Node("if", NodeType.Reserved), parameter, instruction.Count);
        }

        private static Node TimeCorrected(Node value)
        {
            return new Node(value, new Node(" * ", NodeType.Operator), TimeCorrection());
        }

        private static Instruction CreateRule(Node target, string op, Node value, bool count)
        {
            Node expression = new Node(target, new Node(op, NodeType.Operator), value);
            return new Instruction(new Node("Rule", NodeType.Reserved), expression, count);
        }
    }
}
