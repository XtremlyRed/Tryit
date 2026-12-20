# Tryit.Core

Tryit.Core is a general-purpose C# utility library containing command abstractions and a source generator, event aggregation, contexts, workflow activities, configuration, logging, pooling, synchronization helpers, and common extensions. This repository currently contains the core library and its command generator; it does not contain a WPF project.

[![License](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

## Installation

```bash
dotnet add package Tryit.Core
```

The package targets .NET 6, .NET 8, .NET 10, and .NET Standard 2.0. The command source generator is packaged with Tryit.Core as a C# analyzer. For generated commands, use a C# compiler with Roslyn 4.14 or newer. The public API is primarily in the `Tryit` namespace.

```csharp
using Tryit;
```

## Features

This README documents features implemented by the current `Tryit` project. WPF-only controls, dialogs, popups, animations, and converters are not included.

---

## Commands and MVVM

`IsExecuting` is the state exposed by the `ICommand` adapter; the direct typed execution methods call the supplied delegate without entering that adapter lifecycle. Use the same entry point consistently when observing command state. Configure a fallback exception handler with `BindingCommand.SetGlobalCommandExceptionCallback(...)` for exceptions passing through the `ICommand` adapter. Direct execution methods propagate exceptions to their caller.

### Source-generated commands

Add `[BindingCommand]` to an instance method in a partial class. The generator creates a lazily cached command property and private backing field. Generated members are typed as `IBindingCommand`, `IBindingCommand<T>`, `IBindingCommandAsync`, or `IBindingCommandAsync<T>`; concrete implementations are constructed internally.

```csharp
public partial class EditorViewModel
{
    public bool CanSave { get; set; }
    public int SaveCount { get; private set; }

    [BindingCommand(nameof(SaveCommand), nameof(CanSaveDocument))]
    private void Save() => SaveCount++;

    private bool CanSaveDocument() => CanSave;

    [BindingCommand]
    private async Task LoadAsync()
    {
        await LoadDocumentAsync();
    }
}
```

The explicit attribute constructor accepts a command property name and an optional predicate method name. With `[BindingCommand]`, the generator derives the property name from the method name by removing a trailing `Async` and appending `Command` unless the name already ends with `Command`. Supported methods are non-static, non-generic instance methods returning `void`, `Task`, `ValueTask`, `Task<T>`, or `ValueTask<T>`, with zero or one by-value, non-ref-like parameter. `async void`, static/generic methods, and non-partial containing types are rejected with a generator diagnostic. A predicate must be an instance method in the same type, return `bool`, and accept the same parameter list. Async result values are discarded. Predicate changes do not automatically raise command notifications; call `RaiseCanExecuteChanged()` on the generated command when needed.

### Bindable localization resources

Generate a strongly typed resource class for the neutral `.resx` (including its designer file), then add an assembly attribute in the consuming project:

```csharp
[assembly: Tryit.Wpf.LocationResource(typeof(MyApp.Properties.Resources))]
```

The generator creates `LocationResource` and `LocationResourceKeys` in the resource type's namespace. Each accessible static resource property (except `Culture` and `ResourceManager`) becomes a bindable property and an enum member with the same name. XML documentation on each resource property is copied to both generated members. The resource type must be an accessible, non-generic top-level type with an accessible static `Culture` getter and setter. Generated names must not conflict with resource property names; invalid input produces diagnostic `TRYIT002`.

The optional `generatedNamespace` constructor argument selects a different namespace. A null, empty, or whitespace value uses the resource type's namespace. The optional `typeHeader` is prepended to both type names:

```csharp
[assembly: Tryit.Wpf.LocationResource(typeof(MyApp.Properties.Resources), "MyApp.Localization", "App")]
// Generates MyApp.Localization.AppLocationResource and AppLocationResourceKeys.
```

The assembly may declare multiple `LocationResource` attributes, including for the same resource type. Choose distinct namespaces or prefixes so their generated types do not collide:

```csharp
[assembly: Tryit.Wpf.LocationResource(typeof(MyApp.Properties.Resources), "MyApp.Localization", "App")]
[assembly: Tryit.Wpf.LocationResource(typeof(MyApp.Properties.Errors), "MyApp.Localization", "Error")]
```

A nonblank namespace must be a dot-separated C# namespace name (escape keyword segments with `@`); the prefix must produce valid C# type identifiers. Invalid names and conflicts in the target namespace, including between generated types, produce `TRYIT002`. When multiple attributes target the same resource class, their generated wrappers share its static culture; refreshing one wrapper only notifies that wrapper's subscribers.

Bind to `LocationResource.Instance` and call `Refresh(culture)` on the UI thread to change the language and update bindings:

```csharp
var strings = MyApp.Properties.LocationResource.Instance;
strings.Refresh(System.Globalization.CultureInfo.GetCultureInfo("fr-FR"));
// Bind to strings.Greeting or retrieve it by enum:
string? greeting = MyApp.Properties.LocationResource.GetString(MyApp.Properties.LocationResourceKeys.Greeting);
```

`GetString` uses the same resource culture and fallback as the generated property. For standard `.resx` resources, a missing translation or localized resource file falls back through parent cultures to the neutral resource file. Keep the neutral `.resx` embedded and include every default value there. If a key is absent even from the neutral file, the resource property can return `null`; a missing neutral resource manifest is a configuration error. `GetString` also throws `ArgumentOutOfRangeException` for an invalid enum value and `InvalidOperationException` for a non-string resource (which remains available through its typed property).

The `Culture` property is read-only. `Refresh(culture)` sets the underlying resource class's static `Culture` property, affecting all its users. Passing `null` restores the resource manager's current-UI-culture behavior and normal fallback. Each refresh raises `PropertyChanged` synchronously on the calling thread for `Culture` and every generated resource property, even if the culture is unchanged. If the underlying `Culture` or `CurrentUICulture` is changed elsewhere, call `Instance.Refresh(Instance.Culture)` on the UI thread to notify bindings using the current resource culture.

## Core utilities

### Event Manager

A flexible pub/sub event aggregator supporting synchronous and asynchronous events with channel-based messaging.

```csharp
// Create event manager
IEventManager eventManager = new EventManager();

// Subscribe to events
IUnsubscrible subscription = eventManager.GetEvent<UserLoggedInEvent>()
    .Subscribe(e => HandleUserLogin(e), EventThreadPolicy.Current);

// Publish events
eventManager.GetEvent<UserLoggedInEvent>().Publish(new UserLoggedInEvent(user));

// Channel-based messaging
eventManager.GetEvent<NotificationEvent>()
    .Subscribe("alerts", notification => ShowAlert(notification));

eventManager.GetEvent<NotificationEvent>()
    .Publish("alerts", new NotificationEvent("New message"));

// Async events
var asyncEvent = eventManager.GetAsyncEvent<DataChangedEvent>();
await asyncEvent.PublishAsync(new DataChangedEvent());

// Unsubscribe when done
subscription.Unsubscribe();
```

**Dispatch and lifetime:**

- `Current` posts to the `SynchronizationContext` captured at subscription time; if none was captured, it invokes inline. A context does not necessarily represent a particular thread.
- `PublishThread` invokes inline on the publishing execution path. For asynchronous publication, later callbacks may run on a different thread after an await when there is no synchronization context.
- `NewThread` queues to the thread pool; it does not create a dedicated thread. Synchronous `Publish` returns without waiting for posted or queued callbacks. Their exceptions are handled by their execution environment, not by the publisher.
- `PublishAsync` awaits every callback sequentially, including callbacks posted to a context or queued to the thread pool. The first failure or cancellation stops dispatch and propagates to the caller. Await it rather than synchronously blocking a context needed by a subscriber.
- Each publication snapshots the matching channel's subscriptions and dispatches in reverse subscription order. Unsubscribing prevents inclusion in future snapshots but does not cancel callbacks already captured or queued. Inline synchronous exceptions stop dispatch and propagate to the publisher.
- Dispose or unsubscribe each token when no longer needed; callbacks are strongly referenced while subscribed. The default channel is separate from all named channels.

### Context

Type-safe context containers for storing and retrieving values.

```csharp
// Application-wide context
IApplicationContext appContext = new ApplicationContext();

// Store values by type
appContext.SetValue(new UserSettings());
appContext.SetValue("theme", "dark");

// Retrieve values
var settings = appContext.GetValue<UserSettings>();
var theme = appContext.GetValue<string>("theme");

// Safe retrieval
if (appContext.TryGetValue<UserSettings>(out var userSettings))
{
    // Use settings
}
```

### Deferred Execution

Execute actions after a specified delay with debouncing support.

```csharp
// Simple deferred action
IDeferredToken token = Defer.Deferred(500) // 500ms delay
    .Invoke(() => SearchAsync(query));

// Restart the timer (debouncing)
token.Restart();

// With TimeSpan
IDeferredToken token2 = Defer.Deferred(TimeSpan.FromSeconds(1))
    .Invoke(async () => await SaveChangesAsync());

// With context information
Defer.Deferred(1000).Invoke(context =>
{
    Console.WriteLine($"Executed on thread {context.ThreadId}");
    Console.WriteLine($"Was abandoned: {context.IsAbandoned}");
});

// Execute on UI thread
Defer.Deferred(500).Invoke(
    () => UpdateUI(),
    invokeInCurrentThread: true
);

// Dispose to cancel
token.Dispose();
```

### Awaiter (Semaphore Wrapper)

A simple wrapper around SemaphoreSlim for resource management.

```csharp
// Create awaiter with initial and max count
var awaiter = new Awaiter(initialCount: 3, maxCount: 5);

// Wait for resource
await awaiter.WaitAsync();
try
{
    // Use resource
}
finally
{
    awaiter.Release();
}

// Extension methods for locked execution
await awaiter.LockInvokeAsync(async () =>
{
    await DoWorkAsync();
});

// With timeout
bool acquired = await awaiter.WaitAsync(
    millisecondsTimeout: 5000,
    cancellationToken: cts.Token
);
```

### Extension Methods

#### Enumerable Extensions

```csharp
// Null/empty checks
if (collection.IsNullOrEmpty()) { }
if (collection.IsNotNullOrEmpty()) { }

// Conditional filtering
var filtered = items.WhereIf(includeDeleted, x => x.IsDeleted);

// Find index
int index = items.IndexOf(x => x.Id == targetId);

// Pagination
var page = items.Paginate(pageIndex: 2, pageSize: 10);

// ForEach with action
items.ForEach(item => Process(item));
items.ForEach((item, index) => Process(item, index));

// Async ForEach
await items.ForEachAsync(async item => await ProcessAsync(item));

// Join to string
string csv = items.Join(x => x.Name, ", ");

// To read-only collections
IReadOnlyList<T> readOnlyList = items.ToReadOnlyList();
IReadOnlyDictionary<K, V> readOnlyDict = dict.ToReadOnlayDictionary();

// Chunking (for older frameworks)
var chunks = items.Chunk(100);
```

#### Task Extensions

```csharp
// Await TaskCompletionSource directly
var tcs = new TaskCompletionSource<int>();
int result = await tcs;

// Await multiple TaskCompletionSources
var sources = new[] { tcs1, tcs2, tcs3 };
int[] results = await sources;

// Await TimeSpan as delay
await TimeSpan.FromSeconds(1);

// Await collection of tasks
var tasks = items.Select(x => ProcessAsync(x));
await tasks;
```

#### String Extensions

```csharp
// Various string utility methods
string formatted = text.ToTitleCase();
bool isEmpty = text.IsNullOrEmpty();
```

#### DateTime Extensions

```csharp
// DateTime utility methods
var startOfDay = date.GetDayBegin();
var endOfMonth = date.GetMonthEnd();
```

### Type Conversion

Strongly typed conversion for primitive, nullable, and enum values, with custom converter registration.

```csharp
int number = TypeConverterExtensions.Typed("123").ConvertTo<int>();

TypeConverterExtensions.ConvertRegister<string, CustomType>(
    str => CustomType.Parse(str)
);
var custom = TypeConverterExtensions.Typed("value").ConvertTo<CustomType>();
```

Conversion sources retain their static type and are not passed through `object`. Arbitrary `TypeConverter` conversions are not used because they require `object` and may box value types.

### Thrower (Argument Validation)

Utility methods for argument validation with detailed exception messages.

```csharp
public void Process(string input, object data)
{
    Thrower.IsNullOrEmpty(input, nameof(input));
    Thrower.IsNullOrWhiteSpace(input, nameof(input));
    Thrower.IsNull(data, nameof(data));
}
```

---

## Workflow and infrastructure

### Workflow activities

Activities model named steps that share an `IContext`. `CompositeActivity` runs child activities in sequence; `ParallelActivity` starts its children concurrently and waits for all of them to finish. Delegate helpers let you add synchronous or asynchronous work without defining a new activity class.

```csharp
var workflow = new CompositeActivity("Import");
workflow.Add("Read", context => context.SetValue("items", ReadItems()));
workflow.Add("Transform", async context =>
{
    var items = context.GetValue<List<Item>>("items");
    await TransformAsync(items);
});

await workflow.RunAsync(new Context());
```

Parallel child activities share the same context. Protect any shared mutable state accessed by concurrent activities.

### Configuration

`ConfigurationFactory` creates JSON-backed `IConfiguration` instances. Use dot-separated keys to read or write typed values; pass `autoMonitor: true` when file-change monitoring is required.

```csharp
IConfiguration configuration = ConfigurationFactory.GetConfiguration(
    "appsettings.json", autoMonitor: true);

string endpoint = configuration.Read("Service.Endpoint", "https://localhost");
configuration.Write("Service.TimeoutSeconds", 30);
configuration.Reload();
```

### Logging

Create an `ILogger` through `LoggerFactory` and use the severity-specific methods. Messages use .NET composite formatting.

```csharp
ILogger logger = LoggerFactory.GetLogger(this, "ImportService");
logger.Info("Imported {0} records", importedCount);
logger.Error("Import failed: {0}", exception.Message);
```

Supported levels are `Trace`, `Debug`, `Info`, `Warn`, `Error`, and `Fatal`. Log output may be queued and written asynchronously.

### Object and array pools

`SimpleObjectPool<T>` reuses objects created by a factory, with an optional reset callback and maximum pool size. `SimpleArrayPool<T>` rents arrays sized for a requested length and accepts arrays back for reuse.

```csharp
var pool = SimpleObjectPool.Create<StringBuilder>(
    factory: static () => new StringBuilder(),
    resetCallback: static builder => builder.Clear());

StringBuilder builder = pool.Rent();
try
{
    builder.Append("reused");
}
finally
{
    pool.Return(builder);
}

SimpleArrayPool<byte> arrays = SimpleArrayPool<byte>.Shared;
byte[] buffer = arrays.Rent(1500);
try
{
    // Use the buffer; its length is rounded up to a power of two.
}
finally
{
    arrays.Return(buffer);
}
```

### Command queues and notifications

`CommandQueue<T>` and `AsyncCommandQueue<T>` schedule command items as one-shot FIFO work or persistent round-robin work (`CommandType.Once` / `Continuous`). `SyncNotify<T>` provides a producer-consumer queue with asynchronous waits; on frameworks supporting `IAsyncEnumerable`, `GenerateEnumerableAsync()` exposes notified items as an async stream. That async-enumerable extension is not available on .NET Standard 2.0.

### Additional utilities

The library also includes semaphore-based `Awaiter` helpers for guarded asynchronous work, `Folder` path composition and file-system operations, argument-validation helpers in `Thrower`, and collection, task, string, date/time, and numeric extensions. Check the API reference for overload-specific behavior; for example, `WhereIf` conditionally filters a sequence and `Paginate` selects a page.

---

## Contributing
Contributions are welcome. Please submit changes through a pull request and include tests for behavioral changes.

## License

This project is licensed under the MIT License. See [LICENSE](LICENSE) for details.

## Author

[XtremlyRed](https://github.com/XtremlyRed)