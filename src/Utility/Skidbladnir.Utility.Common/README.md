# [Skidbladnir Home](../../../README.md)

## Utility

[![NuGet](https://img.shields.io/nuget/vpre/Skidbladnir.Utility.Common.svg?label=Skidbladnir.Utility.Common)](https://www.nuget.org/packages/Skidbladnir.Utility.Common/absoluteLatest/)
![GitHub release (latest by date)](https://img.shields.io/github/v/release/amest/Skidbladnir)
![GitHub](https://img.shields.io/github/license/amest/Skidbladnir)

### Table of content

### Description

A set of utilities to simplify development that do not fit into a separate assembly and have the ability to general use.

### Install

For use you needed install packages:

```
Install-Package Skidbladnir.Utility.Common
```

### Implementation

1. `Retry` - retry policy implementation. Retries on any exception, supports cancellation and an
   optional delay between attempts.
   Sample:
   ```c#
   var result = await Retry.Do(
       () => DoSomethingAsync(),
       retryCount: 3,
       delay: TimeSpan.FromSeconds(1),
       cancellationToken: cancellationToken);
   ```
2. `Try` - The class contains methods that allow you to perform operations with the ability to handle errors
   Sample:
   ```c#
   var result = await Try.DoAsync(() => DoSomething());
   ```
3. `Pluralization` - Attempts to pluralize the specified text according to the rules of the English language.
   Sample:
   ```c#
   var text = "Index";
   Console.WriteLine(text.Plural()); // Writes: Indexes
   ```
4. `StreamExtensions` - The class contains methods for reading streams to memory. `ReadAllBytesAsync`
   accepts `CancellationToken`; both overloads return exactly the written bytes.
   Sample:
   ```c#
   var streamBytes = fileStream.ReadAllBytes();
   var asyncBytes = await fileStream.ReadAllBytesAsync(cancellationToken);
   ```
5. `ObjectExtensions` - The class contains common methods for `objects`. At now only implement `DeepClone` method.
   Sample:
   ```c#
   var a = new MyObject();
   var cloneA = a.DeepClone();
   ```
6. `Requires` - A static helper class that includes various parameter checking routines. It throws
   `ArgumentNullException` for null objects and `ArgumentException` for null/empty strings.
   Sample:
   ```c#
   string test = "not empty string";
   test.StringNotNullOrEmpty(); // pass without exception
   MyObject a = null;
   a.ObjectNotNull(); // throws ArgumentNullException with text `Object can't be null`
   ```

See the [migration guide](../../../docs/Migration-v2-to-v3.md#utilitycommon) for v2 → v3 changes.