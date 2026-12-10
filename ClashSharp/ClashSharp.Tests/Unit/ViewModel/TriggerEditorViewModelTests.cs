extern alias ClashSharpUi;
using System.ComponentModel;
using System.Globalization;
using ClashSharp.ApplicationModel.Presentation;
using ClashSharp.ApplicationModel.Triggers;
using ClashSharp.Model.Triggers;
using ClashSharpMode = global::ClashSharp.Model.ClashSharpMode;
using ITriggerPresentationSettings = ClashSharpUi::ClashSharp.ViewModel.ITriggerPresentationSettings;
using TriggerAction = global::ClashSharp.Model.Triggers.TriggerAction;
using TriggerActionEditorViewModel = ClashSharpUi::ClashSharp.ViewModel.TriggerActionEditorViewModel;
using TriggerActionKind = global::ClashSharp.Model.Triggers.TriggerActionKind;
using TriggerCondition = global::ClashSharp.Model.Triggers.TriggerCondition;
using TriggerConditionEditorViewModel = ClashSharpUi::ClashSharp.ViewModel.TriggerConditionEditorViewModel;
using TriggerConditionKind = global::ClashSharp.Model.Triggers.TriggerConditionKind;
using TriggerConditionTemplate = ClashSharpUi::ClashSharp.ViewModel.TriggerConditionTemplate;
using TriggerEditorSaveResult = ClashSharpUi::ClashSharp.ViewModel.TriggerEditorSaveResult;
using TriggerEditorViewModel = ClashSharpUi::ClashSharp.ViewModel.TriggerEditorViewModel;
using TriggerEventKind = global::ClashSharp.Model.Triggers.TriggerEventKind;
using TriggerPresentationFactory = ClashSharpUi::ClashSharp.Presentation.Composition.TriggerPresentationFactory;
using TriggersViewModel = ClashSharpUi::ClashSharp.ViewModel.TriggersViewModel;

namespace ClashSharp.Tests.Unit.ViewModel;

/// <summary>Verifies lossless multi-condition editing and asynchronous trigger-definition persistence.</summary>
public sealed partial class TriggerEditorViewModelTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ReloadReflectsGlobalEnablementWithoutWritingSettingsOrDefinitions(bool enabled)
    {
        RecordingDefinitionStore store = new(Catalog(3, CompleteDefinition("alpha", "Alpha")));
        FakeTriggerSettings settings = new() { CurrentValue = !enabled };
        TestApplicationErrorSink errors = new();
        TriggersViewModel model = new(Localize, store, settings, errors);
        List<string?> notifications = [];
        model.PropertyChanged += (_, change) => notifications.Add(change.PropertyName);
        settings.CurrentValue = enabled;

        Assert.True(await model.LoadAsync(CancellationToken.None));

        Assert.Equal(enabled, model.TriggersEnabled);
        Assert.Equal(enabled, model.CanEditTriggers);
        Assert.Equal(!enabled, model.IsDisabledNoticeVisible);
        Assert.Contains(nameof(model.TriggersEnabled), notifications);
        Assert.Contains(nameof(model.CanEditTriggers), notifications);
        Assert.Contains(nameof(model.IsDisabledNoticeVisible), notifications);
        Assert.Equal(0, store.ReplaceCallCount);
        Assert.Empty(errors.Errors);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task NavigationReloadRetainsUnsavedDraftUntilExplicitSaveOrCancel(bool existingTask)
    {
        RecordingDefinitionStore store = new(Catalog(3, CompleteDefinition("alpha", "Alpha")));
        TestApplicationErrorSink errors = new();
        TriggerPresentationFactory factory = new(store, new ClashSharpUi::ClashSharp.Service.AppSettingsService(new Dictionary<string, object>()));
        TriggersViewModel firstPage = factory.CreateViewModel(Localize, errors);
        Assert.True(await firstPage.LoadAsync(CancellationToken.None));
        TriggerEditorViewModel draft = existingTask
            ? Assert.IsType<TriggerEditorViewModel>(firstPage.BeginEdit("alpha"))
            : firstPage.BeginCreate();
        draft.Name = "Unsaved navigation draft";
        TriggerConditionEditorViewModel added = draft.AddCondition(TriggerConditionTemplate.ProxyStarted);
        draft.SelectedCondition = added;

        TriggersViewModel returningPage = factory.CreateViewModel(Localize, errors);
        Assert.True(await returningPage.LoadAsync(CancellationToken.None));
        Assert.Same(draft, returningPage.CurrentEditor);
        Assert.Equal("Unsaved navigation draft", draft.Name);
        Assert.Same(added, draft.SelectedCondition);
        Assert.Contains(added, draft.Conditions);
        Assert.Equal(0, store.ReplaceCallCount);

        returningPage.CancelEdit();
        Assert.Null(factory.CreateViewModel(Localize, errors).CurrentEditor);
        Assert.Equal("Alpha", Assert.Single(store.Current.Tasks).Definition.Name);
        TriggerEditorViewModel savedDraft = returningPage.BeginCreate();
        savedDraft.Name = "Explicitly saved";
        Assert.True(await savedDraft.SaveAsync(CancellationToken.None));
        Assert.Null(factory.CreateViewModel(Localize, errors).CurrentEditor);
        Assert.Contains(store.Current.Tasks, task => task.Definition.Name == "Explicitly saved");
    }

    [Fact]
    public void OptionSelections_FollowSelectedDraftAndPreserveValuesAcrossTemporaryDeselection()
    {
        TriggerEditorViewModel editor = NewEditor();
        TriggerConditionEditorViewModel traffic = editor.AddCondition(TriggerConditionTemplate.RollingTraffic);
        Assert.Same(editor.TrafficScopeOptions[0], editor.SelectedTrafficScopeOption);
        editor.SelectedTrafficScopeOption = editor.TrafficScopeOptions[2];
        Assert.Equal(TriggerTrafficScope.AllTime, traffic.TrafficScope);
        editor.SelectedTrafficScopeOption = null;
        Assert.Equal(TriggerTrafficScope.AllTime, traffic.TrafficScope);

        TriggerConditionEditorViewModel rate = editor.AddCondition(TriggerConditionTemplate.DownloadRate);
        Assert.Same(editor.RateDirectionOptions[1], editor.SelectedRateDirectionOption);
        editor.SelectedRateDirectionOption = editor.RateDirectionOptions[0];
        Assert.Equal(TriggerTrafficDirection.Upload, rate.RateDirection);
        TriggerConditionEditorViewModel notification = editor.AddCondition(TriggerConditionTemplate.NotificationRaised);
        Assert.Same(editor.NotificationLevelOptions[1], editor.SelectedNotificationLevelOption);
        editor.SelectedNotificationLevelOption = editor.NotificationLevelOptions[2];
        Assert.Equal(TriggerNotificationLevel.More, notification.NotificationLevel);

        List<string?> changes = [];
        editor.PropertyChanged += (_, args) => changes.Add(args.PropertyName);
        editor.SelectedCondition = traffic;
        Assert.Contains(nameof(editor.SelectedTrafficScopeOption), changes);
        Assert.Same(editor.TrafficScopeOptions[2], editor.SelectedTrafficScopeOption);
        changes.Clear();
        rate.RateDirection = TriggerTrafficDirection.Download;
        Assert.Empty(changes);
        traffic.TrafficScope = TriggerTrafficScope.CurrentSession;
        Assert.Contains(nameof(editor.SelectedTrafficScopeOption), changes);
        Assert.Same(editor.TrafficScopeOptions[1], editor.SelectedTrafficScopeOption);

        TriggerActionEditorViewModel mode = editor.AddAction(TriggerActionKind.SwitchProxyMode);
        var selectedMode = editor.ProxyModeOptions.Single(option => option.Value == ClashSharpMode.Standby);
        editor.SelectedProxyModeOption = selectedMode;
        Assert.Equal(ClashSharpMode.Standby, mode.ProxyMode);
        editor.SelectedProxyModeOption = null;
        Assert.Same(selectedMode, editor.SelectedProxyModeOption);
        editor.SelectedAction = editor.Actions[0];
        editor.SelectedAction = mode;
        Assert.Same(selectedMode, editor.SelectedProxyModeOption);
        Assert.True(editor.TryBuildDefinition(out TriggerTaskDefinition? definition));
        Assert.Equal(TriggerTrafficScope.CurrentSession,
            Assert.IsType<TrafficConditionParameters>(definition!.Conditions[1].Parameters).Scope);
        Assert.Equal(ClashSharpMode.Standby,
            Assert.IsType<ProxyModeActionParameters>(definition.Actions[1].Parameters).Mode);
    }

    [Fact]
    public async Task OpenEditSaveReload_RoundTripsEveryUntouchedConditionAndActionInOrder()
    {
        TriggerTaskDefinition original = CompleteDefinition("alpha", "Original");
        RecordingDefinitionStore store = new(Catalog(7, original));
        TriggersViewModel list = NewList(store);
        await list.LoadAsync(CancellationToken.None);
        TriggerEditorViewModel editor = Assert.IsType<TriggerEditorViewModel>(list.BeginEdit("alpha"));

        editor.Name = "Renamed";
        bool saved = await editor.SaveAsync(CancellationToken.None);

        Assert.True(saved);
        TriggerTaskDefinition persisted = Assert.Single(store.LastReplacement!);
        Assert.Equal(original.Id, persisted.Id);
        Assert.Equal(original.Revision + 1, persisted.Revision);
        Assert.Equal("Renamed", persisted.Name);
        Assert.Equal(original.IsEnabled, persisted.IsEnabled);
        Assert.Equal(original.Conditions, persisted.Conditions);
        Assert.Equal(original.Actions, persisted.Actions);

        TriggersViewModel reloadedList = NewList(store);
        Assert.True(await reloadedList.LoadAsync(CancellationToken.None));
        TriggerEditorViewModel reloadedEditor = Assert.IsType<TriggerEditorViewModel>(
            reloadedList.BeginEdit("alpha"));
        Assert.True(reloadedEditor.TryBuildDefinition(out TriggerTaskDefinition? reloaded));
        Assert.NotNull(reloaded);
        Assert.Equal(persisted.Id, reloaded.Id);
        Assert.Equal(persisted.Revision, reloaded.Revision);
        Assert.Equal(persisted.Name, reloaded.Name);
        Assert.Equal(persisted.IsEnabled, reloaded.IsEnabled);
        Assert.Equal(persisted.Conditions, reloaded.Conditions);
        Assert.Equal(persisted.Actions, reloaded.Actions);
    }

    [Fact]
    public async Task OpenEditSave_InGermanCulturePreservesFractionalDurationTicks()
    {
        CultureInfo originalCulture = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            TriggerTaskDefinition original = FractionalDurationDefinition();
            RecordingDefinitionStore store = new(Catalog(7, original));
            TriggersViewModel list = NewList(store);
            await list.LoadAsync(CancellationToken.None);
            TriggerEditorViewModel editor = Assert.IsType<TriggerEditorViewModel>(
                list.BeginEdit(original.Id));
            editor.Name = "Umbenannt";

            Assert.True(await editor.SaveAsync(CancellationToken.None));
            TriggerTaskDefinition persisted = Assert.Single(store.LastReplacement!);
            Assert.Equal(original.Conditions, persisted.Conditions);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }
    }

    [Fact]
    public async Task OpenEditSave_PreservesSemanticallyDuplicateConditionsWithDistinctIdentities()
    {
        TriggerTaskDefinition original = new(
            "duplicates",
            2,
            "Duplicates",
            true,
            [
                new TriggerCondition(
                    "first",
                    TriggerConditionKind.Event,
                    new EventConditionParameters(TriggerEventKind.AppEntered)),
                new TriggerCondition(
                    "second",
                    TriggerConditionKind.Event,
                    new EventConditionParameters(TriggerEventKind.AppEntered)),
            ],
            [
                new TriggerAction(
                    TriggerActionKind.SendNotification,
                    new NotificationActionParameters("done")),
            ]);
        RecordingDefinitionStore store = new(Catalog(3, original));
        TriggersViewModel list = NewList(store);
        await list.LoadAsync(CancellationToken.None);
        TriggerEditorViewModel editor = Assert.IsType<TriggerEditorViewModel>(
            list.BeginEdit(original.Id));
        editor.Name = "Renamed";

        Assert.True(await editor.SaveAsync(CancellationToken.None));
        TriggerTaskDefinition persisted = Assert.Single(store.LastReplacement!);
        Assert.Equal(["first", "second"], persisted.Conditions.Select(static condition => condition.Id));
        Assert.Equal(original.Conditions, persisted.Conditions);
    }

    [Fact]
    public async Task CatalogSummary_IncludesTheRollingWindowDuration()
    {
        RecordingDefinitionStore store = new(Catalog(7, CompleteDefinition("alpha", "Alpha")));
        TriggersViewModel list = NewList(store);
        await list.LoadAsync(CancellationToken.None);

        Assert.Contains(
            TimeSpan.FromSeconds(90).ToString("g", CultureInfo.CurrentCulture),
            Assert.Single(list.TriggerTasks).ConditionsSummary,
            StringComparison.CurrentCulture);
    }

    [Fact]
    public void DraftCollections_AddRemoveAndReorderWithoutConstructingDomainObjectsInTheView()
    {
        TriggerEditorViewModel editor = NewEditor();
        TriggerConditionEditorViewModel first = editor.Conditions[0];
        Assert.False(first.CanMoveUp);
        Assert.False(first.CanMoveDown);
        TriggerConditionEditorViewModel traffic = editor.AddCondition(TriggerConditionTemplate.RollingTraffic);
        TriggerConditionEditorViewModel time = editor.AddCondition(TriggerConditionTemplate.SystemTime);
        time.TargetTimeText = "23:15";
        Assert.True(editor.MoveCondition(time, -1));
        Assert.True(editor.RemoveCondition(first));
        Assert.False(time.CanMoveUp);
        Assert.True(time.CanMoveDown);
        Assert.True(traffic.CanMoveUp);
        Assert.False(traffic.CanMoveDown);

        editor.Actions.Clear();
        TriggerActionEditorViewModel close = editor.AddAction(TriggerActionKind.CloseConnections);
        TriggerActionEditorViewModel notification = editor.AddAction(TriggerActionKind.SendNotification);
        notification.NotificationMessage = "finished";
        Assert.True(editor.MoveAction(notification, -1));
        Assert.False(notification.CanMoveUp);
        Assert.True(notification.CanMoveDown);
        Assert.True(close.CanMoveUp);
        Assert.False(close.CanMoveDown);

        Assert.True(editor.TryBuildDefinition(out TriggerTaskDefinition? definition));
        Assert.Equal([time.Id, traffic.Id], definition!.Conditions.Select(static condition => condition.Id));
        Assert.Equal(
            [TriggerActionKind.SendNotification, TriggerActionKind.CloseConnections],
            definition.Actions.Select(static action => action.Kind));
        Assert.Same(close, editor.Actions[1]);
    }

    [Fact]
    public void DuplicateConditionIdentity_IsRejectedBeforePersistence()
    {
        TriggerEditorViewModel editor = NewEditor();
        editor.Conditions.Add(editor.Conditions[0]);

        Assert.False(editor.TryBuildDefinition(out _));
        Assert.Equal("trigger.condition.id.duplicate", editor.ErrorCode);
    }

    [Theory]
    [InlineData("0", "300", TriggerTrafficScope.RollingWindow, "trigger.condition.threshold.invalid")]
    [InlineData("1024", "0", TriggerTrafficScope.RollingWindow, "trigger.condition.window.invalid")]
    [InlineData("1024", "300", (TriggerTrafficScope)999, "trigger.condition.traffic.scope.undefined")]
    public void InvalidTrafficThresholdWindowOrScope_IsRejected(
        string threshold,
        string windowSeconds,
        TriggerTrafficScope scope,
        string expectedCode)
    {
        TriggerEditorViewModel editor = NewEditor();
        editor.Conditions.Clear();
        TriggerConditionEditorViewModel condition = editor.AddCondition(TriggerConditionTemplate.RollingTraffic);
        condition.ThresholdText = threshold;
        condition.WindowSecondsText = windowSeconds;
        condition.TrafficScope = scope;

        Assert.False(editor.TryBuildDefinition(out _));
        Assert.Equal(expectedCode, editor.ErrorCode);
    }

    [Fact]
    public void InvalidSystemTime_IsRejectedBeforePersistence()
    {
        TriggerEditorViewModel editor = NewEditor();
        editor.Conditions.Clear();
        editor.AddCondition(TriggerConditionTemplate.SystemTime).TargetTimeText = "25:90";

        Assert.False(editor.TryBuildDefinition(out _));
        Assert.Equal("trigger.condition.time.invalid", editor.ErrorCode);
    }

    [Fact]
    public void NumericValidation_UsesTheFieldSpecificLocalizedMessage()
    {
        TriggerConditionEditorViewModel connections = TriggerConditionEditorViewModel.Create(
            TriggerConditionTemplate.ActiveConnections,
            Localize);
        connections.ThresholdText = "0";
        TriggerConditionEditorViewModel runtime = TriggerConditionEditorViewModel.Create(
            TriggerConditionTemplate.Runtime,
            Localize);
        runtime.RuntimeSecondsText = "0";

        Assert.False(connections.TryBuild(out _));
        Assert.Equal("Triggers.Validation.PositiveCount", connections.ErrorMessage);
        Assert.False(runtime.TryBuild(out _));
        Assert.Equal("Triggers.Validation.PositiveRuntime", runtime.ErrorMessage);
    }

    [Fact]
    public void InvalidNonSelectedCondition_IsSelectedAndShowsItsFieldSpecificError()
    {
        TriggerEditorViewModel editor = NewEditor();
        editor.Conditions.Clear();
        TriggerConditionEditorViewModel invalid = editor.AddCondition(
            TriggerConditionTemplate.ActiveConnections);
        invalid.ThresholdText = "0";
        editor.AddCondition(TriggerConditionTemplate.Runtime).RuntimeSecondsText = "60";

        Assert.False(editor.TryBuildDefinition(out _));
        Assert.Same(invalid, editor.SelectedCondition);
        Assert.Equal("Triggers.Validation.PositiveCount", invalid.ErrorMessage);
        Assert.Equal(invalid.ErrorMessage, editor.ErrorMessage);

        invalid.ThresholdText = "2";
        Assert.False(editor.HasError);
        Assert.Null(editor.ErrorMessage);
    }

    [Fact]
    public void InvalidRuntime_SummaryRetainsFieldMeaningAcrossSelectionAndClearsWhenCorrected()
    {
        TriggerEditorViewModel editor = NewEditor();
        TriggerConditionEditorViewModel runtime = editor.AddCondition(TriggerConditionTemplate.Runtime);
        runtime.RuntimeSecondsText = "0";

        Assert.False(editor.TryBuildDefinition(out _));
        Assert.Equal("Triggers.Validation.PositiveRuntime", editor.ErrorMessage);
        editor.SelectedCondition = editor.Conditions[0];
        Assert.Equal("Triggers.Validation.PositiveRuntime", editor.ErrorMessage);
        editor.SelectedCondition = runtime;
        runtime.RuntimeSecondsText = "5.5";
        Assert.False(editor.HasError);
        Assert.Null(editor.ErrorMessage);
        Assert.True(editor.TryBuildDefinition(out _));
    }

    [Fact]
    public void InvalidNonSelectedAction_IsSelectedAndShowsItsFieldSpecificError()
    {
        TriggerEditorViewModel editor = NewEditor();
        editor.Actions.Clear();
        TriggerActionEditorViewModel invalid = editor.AddAction(
            TriggerActionKind.SendNotification);
        invalid.NotificationMessage = " ";
        editor.AddAction(TriggerActionKind.CloseConnections);

        Assert.False(editor.TryBuildDefinition(out _));
        Assert.Same(invalid, editor.SelectedAction);
        Assert.Equal("Triggers.Validation.NotificationMessageRequired", invalid.ErrorMessage);
        Assert.Equal(invalid.ErrorMessage, editor.ErrorMessage);

        invalid.NotificationMessage = "corrected";
        Assert.False(editor.HasError);
        Assert.Null(editor.ErrorMessage);
    }

    [Fact]
    public async Task DuplicateName_IsRejectedWithoutCallingTheStore()
    {
        TriggerTaskDefinition first = CompleteDefinition("alpha", "Alpha");
        TriggerTaskDefinition second = CompleteDefinition("beta", "Beta");
        RecordingDefinitionStore store = new(Catalog(2, first, second));
        TriggersViewModel list = NewList(store);
        await list.LoadAsync(CancellationToken.None);
        TriggerEditorViewModel editor = Assert.IsType<TriggerEditorViewModel>(list.BeginEdit("alpha"));
        editor.Name = " beta ";

        Assert.False(await editor.SaveAsync(CancellationToken.None));
        Assert.Equal("trigger.editor.name_duplicate", editor.ErrorCode);
        Assert.Equal(0, store.ReplaceCallCount);
    }

    [Fact]
    public async Task Save_ExposesBusyAndTypedPersistenceFailureState()
    {
        TaskCompletionSource<TriggerEditorSaveResult> completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        TriggerEditorViewModel editor = new(
            Localize,
            original: null,
            existingNames: [],
            (_, _) => completion.Task,
            new TestApplicationErrorSink(),
            newId: "new-task");

        Task<bool> firstSave = editor.SaveAsync(CancellationToken.None);
        Assert.True(editor.IsBusy);
        Assert.False(editor.CanEdit);
        Assert.False(editor.CanCancel);
        Assert.False(editor.CanSave);
        Assert.False(await editor.SaveAsync(CancellationToken.None));
        Assert.Equal("trigger.editor.busy", editor.ErrorCode);
        completion.SetResult(TriggerEditorSaveResult.Failed("trigger.repository.unavailable"));

        Assert.False(await firstSave);
        Assert.False(editor.IsBusy);
        Assert.True(editor.CanEdit);
        Assert.True(editor.CanCancel);
        Assert.True(editor.CanSave);
        Assert.Equal("trigger.repository.unavailable", editor.ErrorCode);
    }

    [Fact]
    public async Task CancelEdit_DuringSaveRetainsTheEditorUntilPersistenceCompletes()
    {
        TaskCompletionSource<TriggerPersistenceResult<TriggerDefinitionCatalog>> completion =
            new(TaskCreationOptions.RunContinuationsAsynchronously);
        TriggerTaskDefinition original = CompleteDefinition("alpha", "Alpha");
        RecordingDefinitionStore store = new(Catalog(3, original))
        {
            ReplaceCompletion = completion,
        };
        TriggersViewModel list = NewList(store);
        await list.LoadAsync(CancellationToken.None);
        TriggerEditorViewModel editor = Assert.IsType<TriggerEditorViewModel>(list.BeginEdit("alpha"));
        editor.Name = "Changed";

        Task<bool> save = editor.SaveAsync(CancellationToken.None);
        Assert.True(editor.IsBusy);
        list.CancelEdit();

        Assert.Same(editor, list.CurrentEditor);
        completion.SetResult(TriggerPersistenceResult.Succeeded(Catalog(
            4,
            CompleteDefinition("alpha", "Changed"))));
        Assert.True(await save);
        Assert.Null(list.CurrentEditor);
    }

    [Fact]
    public void ExitAction_RemainsFinalAcrossAddAndMoveOperations()
    {
        TriggerEditorViewModel editor = NewEditor();
        editor.Actions.Clear();
        TriggerActionEditorViewModel exit = editor.AddAction(TriggerActionKind.ExitApplication);
        TriggerActionEditorViewModel notification = editor.AddAction(TriggerActionKind.SendNotification);
        notification.NotificationMessage = "before exit";

        Assert.Equal([notification, exit], editor.Actions);
        Assert.False(notification.CanMoveUp);
        Assert.False(notification.CanMoveDown);
        Assert.False(exit.CanMoveUp);
        Assert.False(exit.CanMoveDown);
        Assert.False(editor.MoveAction(exit, -1));
        Assert.Equal("trigger.action.exit.must_be_final", editor.ErrorCode);
        Assert.True(editor.TryBuildDefinition(out TriggerTaskDefinition? definition));
        Assert.Equal(TriggerActionKind.ExitApplication, definition!.Actions[^1].Kind);
    }

    [Fact]
    public async Task CatalogMutations_PreserveRowsAndPublishDurableToggleStatesWithoutReset()
    {
        RecordingDefinitionStore store = new(Catalog(3,
            CompleteDefinition("alpha", "Alpha"),
            CompleteDefinition("beta", "Beta")));
        TriggersViewModel list = NewList(store);
        await list.LoadAsync(CancellationToken.None);
        var alpha = list.TriggerTasks[0];
        var beta = list.TriggerTasks[1];
        List<System.Collections.Specialized.NotifyCollectionChangedAction> changes = [];
        list.TriggerTasks.CollectionChanged += (_, args) => changes.Add(args.Action);
        List<bool> alphaStates = [];
        List<bool> betaStates = [];
        alpha.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(alpha.IsEnabled)) { alphaStates.Add(alpha.IsEnabled); }
        };
        beta.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(beta.IsEnabled)) { betaStates.Add(beta.IsEnabled); }
        };

        Assert.True(await list.SetAllTasksEnabledAsync(false, CancellationToken.None));
        Assert.True(await list.SetAllTasksEnabledAsync(true, CancellationToken.None));
        Assert.True(await list.SetTaskEnabledAsync("beta", false, CancellationToken.None));
        Assert.Same(alpha, list.TriggerTasks[0]);
        Assert.Same(beta, list.TriggerTasks[1]);
        Assert.Equal([false, true, true], alphaStates);
        Assert.Equal([false, true, false], betaStates);
        Assert.True(list.CanEnableAllTriggers);
        Assert.True(list.CanDisableAllTriggers);
        Assert.Empty(changes);

        Assert.True(await list.MoveTaskAsync("beta", -1, CancellationToken.None));
        Assert.Same(beta, list.TriggerTasks[0]);
        Assert.Same(alpha, list.TriggerTasks[1]);
        Assert.False(beta.CanMoveUp);
        Assert.True(beta.CanMoveDown);
        Assert.True(alpha.CanMoveUp);
        Assert.False(alpha.CanMoveDown);
        Assert.Equal(System.Collections.Specialized.NotifyCollectionChangedAction.Move, Assert.Single(changes));
        Assert.True(await list.DeleteTaskAsync("beta", CancellationToken.None));
        Assert.Same(alpha, Assert.Single(list.TriggerTasks));
        Assert.False(alpha.CanMoveUp);
        Assert.False(alpha.CanMoveDown);
        Assert.DoesNotContain(System.Collections.Specialized.NotifyCollectionChangedAction.Reset, changes);
    }

    [Fact]
    public async Task BulkAndSingleEnablement_NoOpDoesNotAdvanceRepositoryGeneration()
    {
        TriggerTaskDefinition definition = CompleteDefinition("alpha", "Alpha");
        RecordingDefinitionStore store = new(Catalog(3, definition));
        TriggersViewModel list = NewList(store);
        await list.LoadAsync(CancellationToken.None);

        Assert.True(await list.SetAllTasksEnabledAsync(true, CancellationToken.None));
        Assert.True(await list.SetTaskEnabledAsync("alpha", true, CancellationToken.None));
        Assert.Equal(0, store.ReplaceCallCount);
        Assert.Equal(3, store.Current.Generation);
    }

    [Fact]
    public async Task FailedSingleEnablement_RepublishesThePersistedValueForOneWayBinding()
    {
        RecordingDefinitionStore store = new(Catalog(3, CompleteDefinition("alpha", "Alpha")))
        {
            ReplaceException = new InvalidOperationException("storage failed"),
        };
        TriggersViewModel list = NewList(store);
        await list.LoadAsync(CancellationToken.None);
        var item = Assert.Single(list.TriggerTasks);
        INotifyPropertyChanged notifier = Assert.IsAssignableFrom<INotifyPropertyChanged>(item);
        List<string?> changedProperties = [];
        notifier.PropertyChanged += (_, args) => changedProperties.Add(args.PropertyName);

        Assert.False(await list.SetTaskEnabledAsync("alpha", false, CancellationToken.None));
        Assert.True(item.IsEnabled);
        Assert.Contains(nameof(item.IsEnabled), changedProperties);
    }

    [Fact]
    public async Task MissingTaskEnablement_IsRejectedWithoutWritingTheCatalog()
    {
        RecordingDefinitionStore store = new(Catalog(3, CompleteDefinition("alpha", "Alpha")));
        TriggersViewModel list = NewList(store);
        await list.LoadAsync(CancellationToken.None);

        Assert.False(await list.SetTaskEnabledAsync("missing", false, CancellationToken.None));
        Assert.Equal("trigger.definition.not_found", list.ErrorCode);
        Assert.Equal(0, store.ReplaceCallCount);
    }

    [Fact]
    public async Task MissingTaskDeletion_IsRejectedWithoutWritingTheCatalog()
    {
        RecordingDefinitionStore store = new(Catalog(3, CompleteDefinition("alpha", "Alpha")));
        TriggersViewModel list = NewList(store);
        await list.LoadAsync(CancellationToken.None);

        Assert.False(await list.DeleteTaskAsync("missing", CancellationToken.None));
        Assert.Equal("trigger.definition.not_found", list.ErrorCode);
        Assert.Equal(0, store.ReplaceCallCount);
    }

    [Fact]
    public async Task UnexpectedStoreFailure_IsExposedAsTypedEditorError()
    {
        RecordingDefinitionStore store = new(Catalog(3, CompleteDefinition("alpha", "Alpha")))
        {
            ReplaceException = new InvalidOperationException("storage failed"),
        };
        TestApplicationErrorSink errorSink = new();
        TriggersViewModel list = NewList(store, errorSink);
        await list.LoadAsync(CancellationToken.None);
        TriggerEditorViewModel editor = Assert.IsType<TriggerEditorViewModel>(list.BeginEdit("alpha"));
        editor.Name = "Changed";

        Assert.False(await editor.SaveAsync(CancellationToken.None));
        Assert.Equal("trigger.definition.write_unavailable", editor.ErrorCode);
        Assert.False(editor.IsBusy);
        Assert.False(list.IsBusy);
        ApplicationError error = Assert.Single(errorSink.Errors);
        Assert.Equal("Triggers.Replace", error.OperationName);
        Assert.IsType<InvalidOperationException>(error.Exception);
    }

    [Fact]
    public async Task UnexpectedReadFailure_IsExposedAsTypedListError()
    {
        RecordingDefinitionStore store = new(Catalog(0))
        {
            ReadException = new InvalidOperationException("storage failed"),
        };
        TestApplicationErrorSink errorSink = new();
        TriggersViewModel list = NewList(store, errorSink);

        Assert.False(await list.LoadAsync(CancellationToken.None));
        Assert.Equal("trigger.definition.read_unavailable", list.ErrorCode);
        Assert.Equal("Triggers.Validation.LoadFailed", list.ErrorMessage);
        Assert.False(list.IsBusy);
        ApplicationError error = Assert.Single(errorSink.Errors);
        Assert.Equal("Triggers.Load", error.OperationName);
        Assert.IsType<InvalidOperationException>(error.Exception);
    }

    [Fact]
    public async Task ProcessFatalReadFailure_PropagatesWithoutDiagnosticContainment()
    {
        RecordingDefinitionStore store = new(Catalog(0))
        {
            ReadException = CreateProcessFatalException<OutOfMemoryException>(),
        };
        TestApplicationErrorSink errorSink = new();
        TriggersViewModel list = NewList(store, errorSink);

        await Assert.ThrowsAsync<OutOfMemoryException>(
            () => list.LoadAsync(CancellationToken.None));

        Assert.False(list.IsBusy);
        Assert.Empty(errorSink.Errors);
    }

    [Fact]
    public async Task TypedStorageReadFailure_UsesLoadFailurePresentation()
    {
        RecordingDefinitionStore store = new(Catalog(0))
        {
            ReadResult = TriggerPersistenceResult.Unavailable<TriggerDefinitionCatalog>(
                new TriggerDiagnostic(
                    "trigger.storage.read_failed",
                    TriggerDiagnosticSeverity.Error,
                    null,
                    "read_snapshot",
                    DateTimeOffset.UnixEpoch)),
        };
        TriggersViewModel list = NewList(store);

        Assert.False(await list.LoadAsync(CancellationToken.None));
        Assert.Equal("trigger.storage.read_failed", list.ErrorCode);
        Assert.Equal("Triggers.Validation.LoadFailed", list.ErrorMessage);
        Assert.False(list.IsBusy);
    }

    [Fact]
    public async Task LoadCancellation_PropagatesWithoutLeavingTheListBusy()
    {
        RecordingDefinitionStore store = new(Catalog(0));
        TriggersViewModel list = NewList(store);
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => list.LoadAsync(cancellation.Token));

        Assert.False(list.IsBusy);
        Assert.Null(list.ErrorCode);
    }

    [Fact]
    public async Task SaveCancellation_PropagatesAndRestoresEditorAvailability()
    {
        TriggerEditorViewModel editor = new(
            Localize,
            original: null,
            existingNames: [],
            async (_, cancellationToken) =>
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
                return TriggerEditorSaveResult.Succeeded();
            },
            new TestApplicationErrorSink(),
            newId: "new-task");
        using CancellationTokenSource cancellation = new();

        Task<bool> save = editor.SaveAsync(cancellation.Token);
        Assert.True(editor.IsBusy);
        Assert.False(editor.CanEdit);
        cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => save);
        Assert.False(editor.IsBusy);
        Assert.True(editor.CanEdit);
        Assert.True(editor.CanCancel);
        Assert.True(editor.CanSave);
        Assert.Null(editor.ErrorCode);
    }

    [Fact]
    public async Task UnexpectedSaveDelegateFailure_IsContainedByTheEditor()
    {
        TestApplicationErrorSink errorSink = new();
        TriggerEditorViewModel editor = new(
            Localize,
            original: null,
            existingNames: [],
            (_, _) => Task.FromException<TriggerEditorSaveResult>(
                new InvalidOperationException("save failed")),
            errorSink,
            newId: "new-task");

        Assert.False(await editor.SaveAsync(CancellationToken.None));
        Assert.Equal("trigger.definition.write_unavailable", editor.ErrorCode);
        Assert.False(editor.IsBusy);
        ApplicationError error = Assert.Single(errorSink.Errors);
        Assert.Equal("Triggers.Editor.Save", error.OperationName);
        Assert.IsType<InvalidOperationException>(error.Exception);
    }

    [Fact]
    public async Task ProcessFatalSaveFailure_PropagatesAndRestoresEditorAvailability()
    {
        TestApplicationErrorSink errorSink = new();
        TriggerEditorViewModel editor = new(
            Localize,
            original: null,
            existingNames: [],
            (_, _) => Task.FromException<TriggerEditorSaveResult>(
                CreateProcessFatalException<OutOfMemoryException>()),
            errorSink,
            newId: "new-task");

        await Assert.ThrowsAsync<OutOfMemoryException>(
            () => editor.SaveAsync(CancellationToken.None));

        Assert.False(editor.IsBusy);
        Assert.True(editor.CanSave);
        Assert.Empty(errorSink.Errors);
    }

    [Fact]
    public async Task Conflict_RemainsTypedWhenTheBestEffortRefreshIsUnavailable()
    {
        RecordingDefinitionStore store = new(Catalog(3, CompleteDefinition("alpha", "Alpha")))
        {
            ForceConflict = true,
            ReadExceptionOnCall = 2,
        };
        TriggersViewModel list = NewList(store);
        await list.LoadAsync(CancellationToken.None);
        TriggerEditorViewModel editor = Assert.IsType<TriggerEditorViewModel>(list.BeginEdit("alpha"));
        editor.Name = "Changed";

        Assert.False(await editor.SaveAsync(CancellationToken.None));
        Assert.Equal("trigger.definition.conflict", editor.ErrorCode);
        Assert.Equal("trigger.definition.conflict", list.ErrorCode);
    }

    [Fact]
    public async Task ConflictRefresh_DoesNotAllowTheStaleEditorToOverwriteTheRemoteDefinition()
    {
        TriggerTaskDefinition original = CompleteDefinition("alpha", "Alpha");
        TriggerTaskDefinition remote = CompleteDefinition("alpha", "Remote");
        RecordingDefinitionStore store = new(Catalog(3, original))
        {
            ForceConflict = true,
            ConflictCatalog = Catalog(4, remote),
        };
        TriggersViewModel list = NewList(store);
        await list.LoadAsync(CancellationToken.None);
        TriggerEditorViewModel editor = Assert.IsType<TriggerEditorViewModel>(list.BeginEdit("alpha"));
        editor.Name = "Local";

        Assert.False(await editor.SaveAsync(CancellationToken.None));
        Assert.Equal("Remote", Assert.Single(list.TriggerTasks).Name);
        Assert.True(editor.IsStale);
        Assert.False(editor.CanEdit);
        Assert.False(editor.CanSave);
        Assert.True(editor.CanCancel);
        store.ForceConflict = false;
        editor.Name = "Local retry";

        Assert.False(await editor.SaveAsync(CancellationToken.None));
        Assert.Equal(1, store.ReplaceCallCount);
        Assert.Equal("Remote", Assert.Single(store.Current.Tasks).Definition.Name);
    }

    private static TriggerEditorViewModel NewEditor()
    {
        return new TriggerEditorViewModel(
            Localize,
            original: null,
            existingNames: [],
            (_, _) => Task.FromResult(TriggerEditorSaveResult.Succeeded()),
            new TestApplicationErrorSink(),
            newId: "new-task");
    }

    [Fact]
    public async Task TriggerDataIdentity_RefreshWaitsForAnAcceptedWriteAndThenLoadsTheNewDirectory()
    {
        TriggerTaskDefinition original = CompleteDefinition("old", "Old");
        TaskCompletionSource<TriggerPersistenceResult<TriggerDefinitionCatalog>> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        RecordingDefinitionStore store = new(Catalog(1, original)) { ReplaceCompletion = completion };
        TriggersViewModel page = NewList(store);
        Assert.True(await page.LoadAsync(CancellationToken.None));
        Task<bool> write = page.SetTaskEnabledAsync("old", false, CancellationToken.None);
        Task<bool> refresh = page.RefreshAfterDataChangeAsync(CancellationToken.None);
        Assert.False(refresh.IsCompleted);
        Assert.Equal(1, store.ReadCallCount);
        Guid nextDirectory = Guid.NewGuid();
        store.SetCatalog(new TriggerDefinitionCatalog(1,
            [new TriggerDefinitionCatalogItem(CompleteDefinition("new", "New"), null)], [], nextDirectory));
        completion.SetResult(TriggerPersistenceResult.Succeeded(Catalog(2, original)));

        Assert.True(await write.WaitAsync(TestTimeouts.Completion));
        Assert.True(await refresh.WaitAsync(TestTimeouts.Completion));

        Assert.Equal(nextDirectory, page.CatalogVersion.DataGenerationId);
        Assert.Equal("new", Assert.Single(page.TriggerTasks).Id);
        Assert.Equal(2, store.ReadCallCount);
    }

    [Fact]
    public async Task TriggerDataIdentity_CancelingQueuedRefreshDoesNotCancelTheAcceptedWrite()
    {
        TriggerTaskDefinition original = CompleteDefinition("old", "Old");
        TaskCompletionSource<TriggerPersistenceResult<TriggerDefinitionCatalog>> completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        RecordingDefinitionStore store = new(Catalog(1, original)) { ReplaceCompletion = completion };
        TriggersViewModel page = NewList(store);
        Assert.True(await page.LoadAsync(CancellationToken.None));
        Task<bool> write = page.SetTaskEnabledAsync("old", false, CancellationToken.None);
        using CancellationTokenSource cancellation = new();
        Task<bool> refresh = page.RefreshAfterDataChangeAsync(cancellation.Token);
        cancellation.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => refresh);
        Assert.False(write.IsCompleted);
        completion.SetResult(TriggerPersistenceResult.Succeeded(Catalog(2, original)));
        Assert.True(await write.WaitAsync(TestTimeouts.Completion));
        Assert.False(page.IsBusy);
        Assert.Equal(1, store.ReadCallCount);
    }

    private static TriggersViewModel NewList(
        RecordingDefinitionStore store,
        TestApplicationErrorSink? errorSink = null)
    {
        return new TriggersViewModel(
            Localize,
            store,
            new FakeTriggerSettings(),
            errorSink ?? new TestApplicationErrorSink());
    }

    private static TException CreateProcessFatalException<TException>()
        where TException : Exception =>
        Activator.CreateInstance<TException>();

    private static TriggerTaskDefinition CompleteDefinition(string id, string name)
    {
        return new TriggerTaskDefinition(
            id,
            4,
            name,
            true,
            [
                new TriggerCondition("entered", TriggerConditionKind.Event,
                    new EventConditionParameters(TriggerEventKind.AppEntered)),
                new TriggerCondition("rolling", TriggerConditionKind.Traffic,
                    new TrafficConditionParameters(TriggerTrafficScope.RollingWindow, 1537, TimeSpan.FromSeconds(90))),
                new TriggerCondition("session", TriggerConditionKind.Traffic,
                    new TrafficConditionParameters(TriggerTrafficScope.CurrentSession, 4097)),
                new TriggerCondition("rate", TriggerConditionKind.Rate,
                    new RateConditionParameters(TriggerTrafficDirection.Download, 8193)),
                new TriggerCondition("connections", TriggerConditionKind.ActiveConnections,
                    new ActiveConnectionsConditionParameters(17)),
                new TriggerCondition("runtime", TriggerConditionKind.Runtime,
                    new RuntimeConditionParameters(TimeSpan.FromSeconds(91))),
                new TriggerCondition("time", TriggerConditionKind.SystemTime,
                    new SystemTimeConditionParameters(new TimeOnly(23, 15, 42))),
            ],
            [
                new TriggerAction(TriggerActionKind.SetTransparentProxy, new BooleanActionParameters(true)),
                new TriggerAction(TriggerActionKind.SwitchProxyMode, new ProxyModeActionParameters(ClashSharpMode.RuleTakeover)),
                new TriggerAction(TriggerActionKind.SendNotification, new NotificationActionParameters("  done  ")),
                new TriggerAction(TriggerActionKind.ExitApplication, new NoActionParameters()),
            ]);
    }

    private static TriggerTaskDefinition FractionalDurationDefinition()
    {
        return new TriggerTaskDefinition(
            "fractional",
            2,
            "Fractional",
            true,
            [
                new TriggerCondition(
                    "rolling",
                    TriggerConditionKind.Traffic,
                    new TrafficConditionParameters(
                        TriggerTrafficScope.RollingWindow,
                        1024,
                        TimeSpan.FromTicks(15_000_000))),
                new TriggerCondition(
                    "runtime",
                    TriggerConditionKind.Runtime,
                    new RuntimeConditionParameters(TimeSpan.FromTicks(905_000_000))),
            ],
            [
                new TriggerAction(
                    TriggerActionKind.SendNotification,
                    new NotificationActionParameters("done")),
            ]);
    }

    private static TriggerDefinitionCatalog Catalog(
        long generation,
        params TriggerTaskDefinition[] definitions)
    {
        return new TriggerDefinitionCatalog(
            generation,
            definitions.Select(definition => new TriggerDefinitionCatalogItem(
                definition,
                DateTimeOffset.UnixEpoch.AddDays(generation))),
            []);
    }

    private static string Localize(string key) => key;

    private sealed class FakeTriggerSettings : ITriggerPresentationSettings
    {
        public bool CurrentValue { get; set; } = true;
        public bool IsEnabled => CurrentValue;
    }

    private sealed class RecordingDefinitionStore : ITriggerDefinitionStore
    {
        public void SetCatalog(TriggerDefinitionCatalog catalog) => _current = catalog;
        private TriggerDefinitionCatalog _current;

        public RecordingDefinitionStore(TriggerDefinitionCatalog current)
        {
            _current = current;
        }

        public TriggerDefinitionCatalog Current => _current;

        public int ReplaceCallCount { get; private set; }

        public IReadOnlyList<TriggerTaskDefinition>? LastReplacement { get; private set; }

        public Exception? ReplaceException { get; init; }

        public Exception? ReadException { get; init; }

        public TriggerPersistenceResult<TriggerDefinitionCatalog>? ReadResult { get; init; }

        public int? ReadExceptionOnCall { get; init; }

        public bool ForceConflict { get; set; }

        public TriggerDefinitionCatalog? ConflictCatalog { get; init; }

        public TaskCompletionSource<TriggerPersistenceResult<TriggerDefinitionCatalog>>?
            ReplaceCompletion
        { get; init; }

        public int ReadCallCount { get; private set; }

        public Task<TriggerPersistenceResult<TriggerDefinitionCatalog>> ReadAsync(
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ReadCallCount++;
            if (ReadException is not null || ReadExceptionOnCall == ReadCallCount)
            {
                throw ReadException ?? new InvalidOperationException("read failed");
            }

            return Task.FromResult(
                ReadResult ?? TriggerPersistenceResult.Succeeded(_current));
        }

        public Task<TriggerPersistenceResult<TriggerDefinitionCatalog>> ReplaceAsync(
            TriggerCatalogVersion expectedVersion,
            IReadOnlyList<TriggerTaskDefinition> definitions,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (ReplaceException is not null)
            {
                throw ReplaceException;
            }

            ReplaceCallCount++;
            LastReplacement = definitions.ToArray();
            if (ReplaceCompletion is not null)
            {
                return ReplaceCompletion.Task;
            }

            if (ForceConflict || expectedVersion != _current.Version)
            {
                _current = ConflictCatalog ?? _current;
                return Task.FromResult(TriggerPersistenceResult.Conflict<TriggerDefinitionCatalog>());
            }

            Dictionary<string, DateTimeOffset?> timestamps = _current.Tasks.ToDictionary(
                static task => task.Definition.Id,
                static task => task.LastTriggeredAt,
                StringComparer.Ordinal);
            _current = new TriggerDefinitionCatalog(
                expectedVersion.Generation + 1,
                definitions.Select(definition => new TriggerDefinitionCatalogItem(
                    definition,
                    timestamps.GetValueOrDefault(definition.Id))),
                _current.Diagnostics,
                _current.Version.DataGenerationId);
            return Task.FromResult(TriggerPersistenceResult.Succeeded(_current));
        }
    }
}
