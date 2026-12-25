using System;
using System.Reflection;

/// Minimal test runner: runs every public static void method on classes named *Tests.
static class TestRunner
{
    static int Main()
    {
        int pass = 0, fail = 0;
        foreach (Type t in Assembly.GetExecutingAssembly().GetTypes())
        {
            if (!t.Name.EndsWith("Tests")) continue;
            foreach (MethodInfo m in t.GetMethods(BindingFlags.Public | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                try { m.Invoke(null, null); pass++; }
                catch (TargetInvocationException e)
                {
                    fail++;
                    Console.WriteLine("FAIL " + t.Name + "." + m.Name + ": " + e.InnerException.Message);
                }
            }
        }
        Console.WriteLine(pass + " passed, " + fail + " failed");
        return fail == 0 ? 0 : 1;
    }
}

static class Check
{
    public static void Equal(object expected, object actual, string what = "")
    {
        if (!Equals(expected, actual)) throw new Exception(what + " expected <" + expected + "> got <" + actual + ">");
    }
    public static void True(bool ok, string what) { if (!ok) throw new Exception(what); }
}
