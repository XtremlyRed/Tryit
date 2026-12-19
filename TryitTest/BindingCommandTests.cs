using System.Windows.Input;
using Tryit;

namespace TryitTest.Command
{
    [TestClass]
    [DoNotParallelize]
    public class BindingCommandTests
    {
        [TestInitialize]
        public void TestInitialize()
        {
            // Reset global exception handler before each test
            BindingCommand.SetGlobalCommandExceptionCallback(null!);
        }

        [TestMethod]
        [ExpectedException(typeof(ArgumentNullException))]
        public void Constructor_NullExecute_ThrowsArgumentNullException()
        {
            // Arrange & Act
            new BindingCommand(null!);
        }

        [TestMethod]
        public void Execute_ActionIsCalled()
        {
            // Arrange
            bool executed = false;
            void executeAction()
            {
                executed = true;
            }

            BindingCommand command = new(executeAction);

            // Act
            command.Execute();

            // Assert
            Assert.IsTrue(executed, "The execute action should have been called.");
        }

        [TestMethod]
        public void CanExecute_NoPredicate_ReturnsTrue()
        {
            // Arrange
            BindingCommand command = new(() => { });

            // Act
            bool canExecute = command.CanExecute();

            // Assert
            Assert.IsTrue(canExecute, "CanExecute should return true when no predicate is provided.");
        }

        [TestMethod]
        public void CanExecute_WithPredicate_ReturnsPredicateValue()
        {
            // Arrange
            bool canExecutePredicate = false;
            BindingCommand command = new(() => { }, () => canExecutePredicate);

            // Act & Assert
            Assert.IsFalse(command.CanExecute(), "CanExecute should return the predicate's value (false).");

            canExecutePredicate = true;
            Assert.IsTrue(command.CanExecute(), "CanExecute should return the predicate's value (true).");
        }

        [TestMethod]
        public async Task ICommandExecute_TracksExecutionStateAndRejectsReentry()
        {
            using ManualResetEventSlim release = new(false);
            using ManualResetEventSlim started = new(false);
            BindingCommand? command = null;
            int executionCount = 0;
            command = new BindingCommand(() =>
            {
                Interlocked.Increment(ref executionCount);
                started.Set();
                ((ICommand)command!).Execute(null);
                release.Wait();
            });

            Task execution = Task.Run(() => ((ICommand)command).Execute(null));
            Assert.IsTrue(started.Wait(TimeSpan.FromSeconds(5)), "The command should start executing.");
            bool isExecuting = command.IsExecuting;
            bool canExecute = command.CanExecute();

            release.Set();
            await execution;

            Assert.IsTrue(isExecuting);
            Assert.IsFalse(canExecute);
            Assert.AreEqual(1, executionCount);
            Assert.IsFalse(command.IsExecuting);
            Assert.IsTrue(command.CanExecute());
        }

        [TestMethod]
        public async Task ICommandExecute_IgnoresConcurrentExecutionAttempts()
        {
            using ManualResetEventSlim release = new(false);
            using ManualResetEventSlim started = new(false);
            TaskCompletionSource<bool> finished = new(TaskCreationOptions.RunContinuationsAsynchronously);
            int executionCount = 0;
            BindingCommand command = new(() =>
            {
                Interlocked.Increment(ref executionCount);
                started.Set();
                release.Wait();
            });
            command.CanExecuteChanged += (_, _) =>
            {
                if (!command.IsExecuting)
                {
                    finished.TrySetResult(true);
                }
            };

            Task firstExecution = Task.Run(() => ((ICommand)command).Execute(null));
            Assert.IsTrue(started.Wait(TimeSpan.FromSeconds(5)), "The first execution should start.");
            Task secondExecution = Task.Run(() => ((ICommand)command).Execute(null));
            await secondExecution;

            Assert.AreEqual(1, executionCount);
            release.Set();
            await finished.Task;
            await firstExecution;
            Assert.IsFalse(command.IsExecuting);
        }

        [TestMethod]
        public async Task Execute_DirectCall_BypassesICommandExecutionStateAdapter()
        {
            using ManualResetEventSlim release = new(false);
            using ManualResetEventSlim started = new(false);
            BindingCommand command = new(() =>
            {
                started.Set();
                release.Wait();
            });

            Task execution = Task.Run(command.Execute);
            Assert.IsTrue(started.Wait(TimeSpan.FromSeconds(5)), "The command should start executing.");
            bool isExecuting = command.IsExecuting;
            bool canExecute = command.CanExecute();

            release.Set();
            await execution;

            Assert.IsFalse(isExecuting, "Direct Execute should not enter the ICommand execution-state adapter.");
            Assert.IsTrue(canExecute, "Direct Execute should leave the ICommand adapter's CanExecute state unchanged.");
            Assert.IsFalse(command.IsExecuting);
        }

        [TestMethod]
        public async Task GenericExecute_DirectCall_BypassesICommandExecutionStateAdapter()
        {
            using ManualResetEventSlim release = new(false);
            using ManualResetEventSlim started = new(false);
            BindingCommand<int> command = new(_ =>
            {
                started.Set();
                release.Wait();
            });

            Task execution = Task.Run(() => command.Execute(1));
            Assert.IsTrue(started.Wait(TimeSpan.FromSeconds(5)), "The command should start executing.");
            bool isExecuting = command.IsExecuting;
            bool canExecute = command.CanExecute(1);

            release.Set();
            await execution;

            Assert.IsFalse(isExecuting, "Direct Execute should not enter the ICommand execution-state adapter.");
            Assert.IsTrue(canExecute, "Direct Execute should leave the ICommand adapter's CanExecute state unchanged.");
            Assert.IsFalse(command.IsExecuting);
        }

        [TestMethod]
        public void ICommandCanExecute_NullParameter_EvaluatesPredicate()
        {
            BindingCommand command = new(() => { }, () => false);

            Assert.IsFalse(((ICommand)command).CanExecute(null));
        }

        [TestMethod]
        public void Execute_DirectCall_PropagatesExceptionWithoutUsingGlobalHandler()
        {
            InvalidOperationException expected = new("command failure");
            Exception? receivedException = null;
            BindingCommand.SetGlobalCommandExceptionCallback(exception => receivedException = exception);
            BindingCommand command = new(() => throw expected);

            Assert.ThrowsException<InvalidOperationException>(command.Execute);
            Assert.IsNull(receivedException, "The direct API should propagate exceptions rather than invoke the ICommand exception adapter.");
        }

        [TestMethod]
        public async Task ICommandExecute_UsesGlobalExceptionHandlerAndResetsState()
        {
            InvalidOperationException expected = new("command failure");
            Exception? receivedException = null;
            BindingCommand.SetGlobalCommandExceptionCallback(exception => receivedException = exception);
            BindingCommand command = new(() => throw expected);

            ((ICommand)command).Execute(null);
            await Task.Yield();

            Assert.AreSame(expected, receivedException);
            Assert.IsFalse(command.IsExecuting);
        }

        [TestMethod]
        public void Execute_DirectCallWithoutHandler_PropagatesException()
        {
            BindingCommand.SetGlobalCommandExceptionCallback(null!);
            BindingCommand command = new(() => throw new InvalidOperationException());

            Assert.ThrowsException<InvalidOperationException>(command.Execute);
        }

        [TestMethod]
        public void ImplicitOperator_FromAction_CreatesCommand()
        {
            // Arrange
            bool executed = false;
            Action action = () => executed = true;

            // Act
            BindingCommand command = action;
            command.Execute();

            // Assert
            Assert.IsNotNull(command);
            Assert.IsTrue(executed, "The action converted to a command should execute.");
        }
    }
}
