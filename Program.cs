
using System;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using System.Collections.Generic;

class CSharpToCppCompiler
{
    private HashSet<string> includes;
    private List<string> diagnostics;

    public CSharpToCppCompiler()
    {
        Reset();
    }

    private void Reset()
    {
        includes = new HashSet<string>();
        diagnostics = new List<string>();

        includes.Add("<iostream>");
        includes.Add("<string>");
        includes.Add("<memory>");
    }

    // Main transpilation method
    public string Compile(string csharpCode)
    {
        Reset();

        try
        {
            string code = csharpCode;
            code = code.Replace("\r\n", "\n");

            if (Regex.IsMatch(code, @"\bList\s*<"))
                includes.Add("<vector>");

            if (Regex.IsMatch(code, @"\bDictionary\s*<"))
                includes.Add("<unordered_map>");

            if (Regex.IsMatch(code, @"\bMath\."))
                includes.Add("<cmath>");

            if (Regex.IsMatch(code, @"\bConsole\."))
                includes.Add("<iostream>");

            includes.Add("<algorithm>");

            // Remove using statements
            code = Regex.Replace(
                code,
                @"^\s*using\s+[A-Za-z0-9_.]+\s*;\s*$",
                "",
                RegexOptions.Multiline);

            // Convert namespaces
            code = Regex.Replace(
                code,
                @"namespace\s+([A-Za-z0-9_.]+)\s*\{",
                m => "namespace " + m.Groups[1].Value.Replace(".", "::") + " {");

            // Convert interfaces
            code = Regex.Replace(
                code,
                @"interface\s+([A-Za-z0-9_]+)\s*\{",
                m => "class " + m.Groups[1].Value +
                " {\npublic:\n    virtual ~" +
                m.Groups[1].Value + "() = default;");

            // Convert class inheritance
            code = Regex.Replace(
                code,
                @"class\s+([A-Za-z0-9_]+)\s*:\s*([A-Za-z0-9_,\s]+)\{",
                m =>
                {
                    string name = m.Groups[1].Value;
                    string bases = m.Groups[2].Value;

                    string[] list = bases.Split(',');
                    string cppBases = "";

                    for (int i = 0; i < list.Length; i++)
                    {
                        string b = list[i].Trim();

                        if (b.Length > 0)
                        {
                            if (cppBases.Length > 0)
                                cppBases += ", ";

                            cppBases += "public " + b;
                        }
                    }

                    return "class " + name + " : " +
                           cppBases + " {\npublic:";
                });

            // Convert normal classes
            code = Regex.Replace(
                code,
                @"class\s+([A-Za-z0-9_]+)\s*\{",
                "class $1 {\npublic:");

            // Convert basic types
            code = Regex.Replace(code, @"\bstring\b", "std::string");
            code = Regex.Replace(code, @"\bboolean\b", "bool");
            code = Regex.Replace(code, @"\bobject\b", "std::shared_ptr<void>");
            code = Regex.Replace(code, @"\bvar\b", "auto");
            code = Regex.Replace(code, @"\bnull\b", "nullptr");

            // Convert List
            code = Regex.Replace(
                code,
                @"\bList\s*<\s*([^<>]+)\s*>",
                "std::vector<$1>");

            // Convert Dictionary
            code = Regex.Replace(
                code,
                @"\bDictionary\s*<\s*([^,<>]+)\s*,\s*([^<>]+)\s*>",
                "std::unordered_map<$1, $2>");

            // Convert Main methods
            code = Regex.Replace(
                code,
                @"static\s+void\s+Main\s*\([^)]*\)",
                "int main(int argc, char* argv[])");

            code = Regex.Replace(
                code,
                @"static\s+int\s+Main\s*\([^)]*\)",
                "int main(int argc, char* argv[])");

            // Convert Console.WriteLine
            code = Regex.Replace(
                code,
                @"Console\.WriteLine\s*\((.*?)\);",
                m =>
                {
                    string content = m.Groups[1].Value.Trim();

                    if (content.Length == 0)
                        return "std::cout << std::endl;";

                    return "std::cout << " +
                           FormatPrintExpression(content) +
                           " << std::endl;";
                });

            // Convert Console.Write
            code = Regex.Replace(
                code,
                @"Console\.Write\s*\((.*?)\);",
                m =>
                {
                    string content = m.Groups[1].Value.Trim();

                    return "std::cout << " +
                           FormatPrintExpression(content) + ";";
                });

            // Convert simple properties
            code = Regex.Replace(
                code,
                @"(public|private|protected)?\s*" +
                @"([A-Za-z0-9_:<>\s*]+)\s+" +
                @"([A-Za-z0-9_]+)\s*\{\s*get;\s*set;\s*\}",
                m =>
                {
                    string type = m.Groups[2].Value.Trim();
                    string name = m.Groups[3].Value;

                    return "private:\n    " + type +
                    " m_" + name + ";\npublic:\n    " +
                    type + " Get" + name +
                    "() const { return m_" + name + "; }\n    " +
                    "void Set" + name +
                    "(const " + type +
                    "& val) { m_" + name + " = val; }";
                });

            // Convert foreach
            code = Regex.Replace(
                code,
                @"foreach\s*\(\s*(?:auto|var|" +
                @"const\s+auto&|[A-Za-z0-9_:<>&*]+)\s+" +
                @"([A-Za-z0-9_]+)\s+in\s+([^)]+)\)",
                "for (const auto& $1 : $2)");

            // Convert new vector
            code = Regex.Replace(
                code,
                @"new\s+std::vector<([^>]+)>\(\)",
                "std::vector<$1>()");

            // Convert object allocation
            code = Regex.Replace(
                code,
                @"new\s+([A-Za-z0-9_:]+)\s*\((.*?)\)",
                m =>
                {
                    string type = m.Groups[1].Value;
                    string args = m.Groups[2].Value;

                    if (type == "int" || type == "float" ||
                        type == "double" || type == "bool" ||
                        type == "std::string")
                    {
                        return type + "(" + args + ")";
                    }

                    return "std::make_shared<" +
                           type + ">(" + args + ")";
                });

            // Convert common members
            code = Regex.Replace(code, @"\.Length\b", ".length()");
            code = Regex.Replace(code, @"\.Count\b", ".size()");
            code = Regex.Replace(code, @"\.Add\(", ".push_back(");
            code = Regex.Replace(code, @"\.ToString\(\)", "");

            // Convert Math functions
            code = Regex.Replace(code, @"Math\.Max\(", "std::max(");
            code = Regex.Replace(code, @"Math\.Min\(", "std::min(");
            code = Regex.Replace(code, @"Math\.Sqrt\(", "std::sqrt(");

            // Generate headers
            string headerList = "";

            foreach (string inc in includes)
                headerList += "#include " + inc + "\n";

            return headerList + "\n" + code.Trim() + "\n";
        }
        catch (Exception ex)
        {
            return "// Transpilation error: " + ex.Message;
        }
    }

    // Convert print expressions
    private string FormatPrintExpression(string expr)
    {
        // Basic string interpolation
        if (expr.StartsWith("$\"") && expr.EndsWith("\""))
        {
            string inside = expr.Substring(2, expr.Length - 3);
            string[] parts = Regex.Split(inside, @"(\{.*?\})");

            string result = "";

            foreach (string part in parts)
            {
                if (part.StartsWith("{") && part.EndsWith("}"))
                {
                    if (result.Length > 0)
                        result += " << ";

                    result += part.Substring(1, part.Length - 2);
                }
                else if (part.Length > 0)
                {
                    if (result.Length > 0)
                        result += " << ";

                    result += "\"" + part + "\"";
                }
            }

            return result;
        }

        // Convert concatenation to C++ stream
        return Regex.Replace(expr, @"\s*\+\s*", " << ");
    }
}

class Program
{
    static int Main(string[] args)
    {
        Console.Clear();
        Console.BackgroundColor = ConsoleColor.White;
        Console.ForegroundColor = ConsoleColor.Black;
        Console.Clear();

        Console.WriteLine("C# TO C++ TRANSPILER");
        Console.WriteLine("=====================");
        Console.WriteLine();

        // Require two command line arguments
        if (args.Length != 2)
        {
            Console.WriteLine("Usage:");
            Console.WriteLine("Transpiler.exe input.cs output.cpp");
            Console.WriteLine();

            Console.WriteLine("Example:");
            Console.WriteLine("Transpiler.exe program.cs program.cpp");

            return 1;
        }

        string inputFile = args[0];
        string outputFile = args[1];

        try
        {
            if (!File.Exists(inputFile))
            {
                Console.WriteLine("Input file not found:");
                Console.WriteLine(inputFile);
                return 1;
            }

            Console.WriteLine("Input : " + inputFile);
            Console.WriteLine("Output: " + outputFile);
            Console.WriteLine();

            // Read source file
            string source = File.ReadAllText(inputFile);

            // Compile / transpile
            CSharpToCppCompiler compiler = new CSharpToCppCompiler();
            string cppCode = compiler.Compile(source);

            // Write generated C++ file
            File.WriteAllText(outputFile, cppCode, Encoding.UTF8);

            Console.WriteLine("Transpilation completed.");
            Console.WriteLine();
            Console.WriteLine("Output saved successfully.");

            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine("Error:");
            Console.WriteLine(ex.Message);
            return 1;
        }
    }
}
