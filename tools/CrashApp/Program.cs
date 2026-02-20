// Minimal .NET app that crashes to produce a coredump for DAC testing.
// Allocates various objects, spawns threads, uses generics/statics, then crashes.

using System.Collections.Concurrent;

Console.WriteLine("CrashApp: Allocating objects...");

// Strings and arrays on the GC heap
var strings = new string[100];
for (int i = 0; i < strings.Length; i++)
    strings[i] = $"String number {i} with some padding to make it interesting";

var arrays = new int[10][];
for (int i = 0; i < arrays.Length; i++)
    arrays[i] = Enumerable.Range(0, 100 * (i + 1)).ToArray();

// Generic types to exercise MethodTable/EEClass variety
var dict = new Dictionary<string, List<int>>();
for (int i = 0; i < 20; i++)
    dict[$"key_{i}"] = [i, i * 2, i * 3];

var concurrentBag = new ConcurrentBag<object>();
for (int i = 0; i < 50; i++)
    concurrentBag.Add(new KeyValuePair<int, string>(i, $"val_{i}"));

// Static fields
TypeWithStatics.Initialize();
GenericHolder<string>.Value = "hello from generic static";
GenericHolder<int>.Value = 42;
GenericHolder<List<double>>.Value = [1.0, 2.0, 3.0];

// Spin up threads that block so they show up in the dump with interesting stacks
var barrier = new Barrier(4); // 3 worker threads + main
var threads = new Thread[3];
for (int i = 0; i < threads.Length; i++)
{
    int id = i;
    threads[i] = new Thread(() =>
    {
        Thread.CurrentThread.Name = $"CrashApp Worker {id}";
        // Each thread allocates something so there's per-thread data
        var local = new byte[1024 * (id + 1)];
        Array.Fill(local, (byte)(id + 1));
        barrier.SignalAndWait(); // sync with main
        barrier.SignalAndWait(); // wait for main to crash (will never return)
    })
    { IsBackground = true };
    threads[i].Start();
}

// Wait for all workers to be ready
barrier.SignalAndWait();

Console.WriteLine("CrashApp: All threads ready. Throwing unhandled exception...");
throw new InvalidOperationException("Intentional crash for DAC testing");

// Types that create interesting static field and generic patterns
class TypeWithStatics
{
    public static string? StaticString;
    public static int StaticInt;
    public static object?[] StaticArray = new object[10];

    public static void Initialize()
    {
        StaticString = "static string value";
        StaticInt = 0x12345678;
        for (int i = 0; i < StaticArray.Length; i++)
            StaticArray[i] = new object();
    }
}

class GenericHolder<T>
{
    public static T? Value;
}
