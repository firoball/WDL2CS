using System;
using System.Collections.Generic;

namespace WDL2CS
{
    [Flags]
    enum ModernizeOptions
    {
        None = 0,
        /// <summary>Skip and numeric IF_* jump parameters become jumps to labels.</summary>
        SkipToGoto = 1,
        /// <summary>Encloses the instructions guarded by IF_* and ELSE in braces.</summary>
        Blocks = 2,
        /// <summary>IF_* becomes if (condition) with a block.</summary>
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

            BraceElse(actionName, instructions);
            if ((options & ModernizeOptions.SkipToGoto) != 0)
                ResolveJumps(actionName, instructions);
            if ((options & (ModernizeOptions.Blocks | ModernizeOptions.Conditions)) != 0)
                ResolveConditions(actionName, instructions);
            if ((options & ModernizeOptions.BlockSafeJumps) != 0)
                FlattenJumpTargets(actionName, instructions);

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
        public static int LabelIndex(Instruction instruction)
        {
            return (IsCommand(instruction, "if_max") || IsCommand(instruction, "if_min")) ? 1 : 2;
        }

        public static bool HasJumpLabel(Instruction instruction)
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

        /* The engine runs an action as a flat list of instructions:
         * every statement is one instruction, including IF_*, IF, WHILE, ELSE and the closing
         * bracket of WHILE (jump back). Jump labels and other brackets are no instructions.
         * SKIP n skips n instructions. IF_* without jump parameter skips one instruction if the
         * condition is false. Reaching ELSE skips its block. Jumping past the end ends the action.
         */

        //ELSE without brackets gets a block containing the following instruction
        private static void BraceElse(string actionName, List<Instruction> instructions)
        {
            for (int i = instructions.Count - 1; i >= 0; i--)
            {
                if (!IsCommand(instructions[i], "else") || (i < instructions.Count - 1 && IsCommand(instructions[i + 1], "{")))
                    continue;

                if (i < instructions.Count - 1)
                {
                    instructions.Insert(CountInstructionGroup(instructions, i + 1), new Instruction(new Node("}"), false));
                    instructions.Insert(i + 1, new Instruction(new Node("{"), false));
                }
                else
                {
                    Console.WriteLine("(W) ACTION remove incomplete statement in " + actionName + ": " + instructions[i].Command);
                    instructions.RemoveAt(i);
                }
            }
        }

        //instructions as counted by the engine
        private static List<Instruction> CountedInstructions(List<Instruction> instructions)
        {
            List<Instruction> counted = new List<Instruction>();
            Stack<bool> loops = new Stack<bool>();
            for (int i = 0; i < instructions.Count; i++)
            {
                Instruction instruction = instructions[i];
                if (IsCommand(instruction, "{"))
                    loops.Push(i > 0 && IsCommand(instructions[i - 1], "while"));
                else if (IsCommand(instruction, "}"))
                {
                    if (loops.Count > 0 && loops.Pop())
                        counted.Add(instruction);
                }
                else if (instruction.Count && instruction.CommandType != NodeType.GotoLabel)
                    counted.Add(instruction);
            }
            return counted;
        }

        //replaces SKIP and numeric jump parameters of IF_* with jumps to labels
        private static void ResolveJumps(string actionName, List<Instruction> instructions)
        {
            List<Instruction> counted = CountedInstructions(instructions);
            Dictionary<int, string> labels = new Dictionary<int, string>();
            //instructions are replaced after all labels are placed, null removes the instruction
            Dictionary<Instruction, Instruction> replacements = new Dictionary<Instruction, Instruction>();

            for (int k = 0; k < counted.Count; k++)
            {
                Instruction instruction = counted[k];
                bool skip = IsCommand(instruction, "skip");
                int parameter = skip ? 0 : LabelIndex(instruction);
                if (!skip && !(IsOldIf(instruction) && ConditionOperator(instruction) != null && HasJumpLabel(instruction)))
                    continue;

                if (instruction.Parameters.Count == 0)
                {
                    Console.WriteLine("(W) ACTION remove incomplete statement in " + actionName + ": " + instruction.Command);
                    replacements.Add(instruction, null);
                    continue;
                }

                //a second jump label ("else" target) is not supported
                if (!skip && instruction.Parameters.Count > parameter + 1)
                    Console.WriteLine("(W) ACTION ignoring additional parameter in " + actionName + ": " +
                        instruction.Command + " " + string.Join(", ", instruction.Parameters));

                if (!Int32.TryParse(instruction.Parameters[parameter].Data, out int num))
                {
                    //SKIP is used like goto with a label instead of a number
                    if (skip)
                        replacements.Add(instruction, CreateGoto(instruction.Parameters[0], instruction.Count));
                    continue;
                }

                //negative numbers count backwards from the jumping instruction
                int target = num < 0 ? k + num : k + num + 1;
                if (target < 0)
                {
                    Console.WriteLine("(W) ACTION remove invalid statement in " + actionName + ": " + instruction.Command + " " + num);
                    replacements.Add(instruction, null);
                }
                else if (skip && target >= counted.Count)
                {
                    replacements.Add(instruction, CreateEnd(instruction.Count));
                }
                else
                {
                    Node label = new Node(Target(instructions, counted, labels, "skipto", target), NodeType.Identifier);
                    replacements.Add(instruction, skip ? CreateGoto(label, instruction.Count) : instruction.WithParameter(parameter, label));
                }
            }

            foreach (KeyValuePair<Instruction, Instruction> replacement in replacements)
            {
                int pos = IndexOf(instructions, replacement.Key);
                if (replacement.Value == null)
                    instructions.RemoveAt(pos);
                else
                    instructions[pos] = replacement.Value;
            }
        }

        //label in front of the counted instruction with index target, inserted on first use
        private static string Target(List<Instruction> instructions, List<Instruction> counted, Dictionary<int, string> labels, string prefix, int target)
        {
            target = Math.Min(target, counted.Count);
            if (labels.TryGetValue(target, out string label))
                return label;

            label = prefix + target;
            labels.Add(target, label);

            if (target == counted.Count)
            {
                instructions.Add(CreateLabel(label));
                instructions.Add(CreateEnd(false));
            }
            else
            {
                int pos = IndexOf(instructions, counted[target]);
                //ELSE skips its block
                if (IsCommand(counted[target], "else") && pos < instructions.Count - 1 && IsCommand(instructions[pos + 1], "{"))
                    pos = FindBlockEnd(instructions, pos + 1);
                instructions.Insert(pos, CreateLabel(label));
            }
            return label;
        }

        //turns IF_* without jump parameter into a block, or into jumps if more than a
        //single statement is affected
        private static void ResolveConditions(string actionName, List<Instruction> instructions)
        {
            List<Instruction> counted = CountedInstructions(instructions);
            Dictionary<int, string> labels = new Dictionary<int, string>();

            //front to back, as labels inserted here affect the following IF_*
            for (int k = 0; k < counted.Count; k++)
            {
                Instruction instruction = counted[k];
                if (!IsOldIf(instruction) || ConditionOperator(instruction) == null || instruction.Parameters.Count != LabelIndex(instruction))
                    continue;

                int pos = IndexOf(instructions, instruction);
                if (pos == instructions.Count - 1)
                {
                    Console.WriteLine("(W) ACTION remove incomplete statement in " + actionName + ": " + instruction.Command);
                    instructions.RemoveAt(pos);
                    continue;
                }

                Instruction next = instructions[pos + 1];
                if (IsSimple(next))
                {
                    instructions.Insert(pos + 2, new Instruction(new Node("}"), false));
                    instructions.Insert(pos + 1, new Instruction(new Node("{"), false));
                }
                else if (IsCommand(next, "else") && pos + 2 < instructions.Count && IsCommand(instructions[pos + 2], "{"))
                {
                    //IF_* skips the ELSE instruction: its block runs if the condition is false
                    string label = "endelse" + k;
                    int end = FindBlockEnd(instructions, pos + 2);
                    instructions.Insert(end, CreateLabel(label));
                    instructions.RemoveAt(end - 1);
                    instructions.RemoveRange(pos + 1, 2);
                    instructions[pos] = instruction.WithParameter(LabelIndex(instruction), new Node(label, NodeType.Identifier));
                }
                else
                {
                    string label = "then" + k;
                    string skipped = Target(instructions, counted, labels, "false", k + 2);
                    pos = IndexOf(instructions, instruction);
                    instructions[pos] = instruction.WithParameter(LabelIndex(instruction), new Node(label, NodeType.Identifier));
                    instructions.Insert(pos + 1, CreateGoto(new Node(skipped, NodeType.Identifier), false));
                    instructions.Insert(pos + 2, CreateLabel(label));
                }
            }
        }

        //statement which can be enclosed in a block on its own
        private static bool IsSimple(Instruction instruction)
        {
            return instruction.CommandType != NodeType.GotoLabel && !IsOldIf(instruction) &&
                !IsCommand(instruction, "{") && !IsCommand(instruction, "}") && !IsCommand(instruction, "if") &&
                !IsCommand(instruction, "while") && !IsCommand(instruction, "else");
        }

        private static int IndexOf(List<Instruction> instructions, Instruction instruction)
        {
            return instructions.FindIndex(x => ReferenceEquals(x, instruction));
        }

        private static Instruction CreateEnd(bool count)
        {
            return new Instruction(new Node("END", NodeType.Reserved), count);
        }

        private static Instruction CreateLabel(string name)
        {
            return new Instruction(new Node(name, NodeType.GotoLabel), false);
        }

        private static Instruction CreateGoto(Node label, bool count)
        {
            return new Instruction(new Node("goto", NodeType.Reserved), label, count);
        }

        //identify nested "IF_" instructions and test for opening brackets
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

        //C# does not allow jumping into a block: blocks containing the target of an outside jump
        //are replaced by gotos
        //if (c) { a } else { b } becomes if (c) { goto body; } b; goto endif; body: a; endif:
        //while (c) { a } becomes loop: if (c) { goto body; } goto end; body: a; goto loop; end:
        private static void FlattenJumpTargets(string actionName, List<Instruction> instructions)
        {
            //inner blocks have higher indices and are processed first
            for (int i = instructions.Count - 2; i >= 0; i--)
            {
                Instruction instruction = instructions[i];
                bool loop = IsCommand(instruction, "while");
                if (!(loop || IsCommand(instruction, "if")) || !IsCommand(instructions[i + 1], "{"))
                    continue;

                int end = FindBlockEnd(instructions, i + 1); //position following the block
                bool hasElse = !loop && end + 1 < instructions.Count && IsCommand(instructions[end], "else") && IsCommand(instructions[end + 1], "{");
                int next = hasElse ? FindBlockEnd(instructions, end + 1) : end;

                if (!IsEntered(instructions, i + 1, end) && !(hasElse && IsEntered(instructions, end + 1, next)))
                    continue;

                List<Instruction> body = instructions.GetRange(i + 2, end - i - 3);
                string bodyLabel = "body_" + i;
                string endLabel = (loop ? "endwhile_" : "endif_") + i;

                List<Instruction> flat = new List<Instruction>();
                if (loop)
                    flat.Add(CreateLabel("loop_" + i));
                flat.Add(new Instruction(new Node("if"), instruction.Parameters, true));
                flat.Add(new Instruction(new Node("{"), false));
                flat.Add(CreateGoto(new Node(bodyLabel, NodeType.Identifier), false));
                flat.Add(new Instruction(new Node("}"), false));
                if (hasElse)
                    flat.AddRange(instructions.GetRange(end + 2, next - end - 3));
                flat.Add(CreateGoto(new Node(endLabel, NodeType.Identifier), false));
                flat.Add(CreateLabel(bodyLabel));
                if (loop)
                {
                    ReplaceBreaks(body, endLabel);
                    flat.AddRange(body);
                    flat.Add(CreateGoto(new Node("loop_" + i, NodeType.Identifier), false));
                }
                else
                {
                    flat.AddRange(body);
                }
                flat.Add(CreateLabel(endLabel));

                instructions.RemoveRange(i, next - i);
                instructions.InsertRange(i, flat);
            }

            //ELSE blocks without preceding IF block cannot be replaced
            for (int i = 1; i < instructions.Count - 1; i++)
            {
                if (IsCommand(instructions[i], "else") && !IsCommand(instructions[i - 1], "}") &&
                    IsCommand(instructions[i + 1], "{") && IsEntered(instructions, i + 1, FindBlockEnd(instructions, i + 1)))
                    Console.WriteLine("(W) ACTION unsupported jump into isolated ELSE in " + actionName);
            }
        }

        //true if a label between start and end is the target of a jump from outside of this range
        private static bool IsEntered(List<Instruction> instructions, int start, int end)
        {
            HashSet<string> labels = new HashSet<string>();
            for (int i = start; i < end; i++)
            {
                if (instructions[i].CommandType == NodeType.GotoLabel)
                    labels.Add(instructions[i].Command);
            }

            for (int i = 0; i < instructions.Count; i++)
            {
                if (i >= start && i < end)
                    continue;

                string label = JumpLabel(instructions[i]);
                if (label != null && labels.Contains(label))
                    return true;
            }
            return false;
        }

        //label targeted by an instruction, null if it does not jump
        private static string JumpLabel(Instruction instruction)
        {
            if (IsCommand(instruction, "goto") && instruction.Parameters.Count > 0)
                return instruction.Parameters[0].Data;
            if (IsOldIf(instruction) && ConditionOperator(instruction) != null && HasJumpLabel(instruction))
                return instruction.Parameters[LabelIndex(instruction)].Data;
            return null;
        }

        //BREAK of a replaced loop becomes goto; BREAK of inner loops is kept
        private static void ReplaceBreaks(List<Instruction> body, string label)
        {
            for (int i = 0; i < body.Count; i++)
            {
                if (IsCommand(body[i], "while") && i < body.Count - 1 && IsCommand(body[i + 1], "{"))
                    i = FindBlockEnd(body, i + 1) - 1;
                else if (IsCommand(body[i], "break"))
                    body[i] = CreateGoto(new Node(label, NodeType.Identifier), body[i].Count);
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

                if ((options & ModernizeOptions.Conditions) != 0 && IsOldIf(instruction) && CanConvert(instruction) &&
                    (HasJumpLabel(instruction) || (i < instructions.Count - 1 && IsCommand(instructions[i + 1], "{"))))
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
