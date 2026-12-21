using Microsoft.Extensions.DependencyInjection;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.ChatCompletion;
using Receptionist.Abstractions;
using Receptionist.Ai.Booking;
using Receptionist.Ai.CallControl;
using Receptionist.Ai.CallLog;
using Receptionist.Ai.Guardrails;
using Receptionist.Ai.Intake;
using Receptionist.Ai.Knowledge;
using Receptionist.Ai.Notifications;
using Receptionist.Ai.Tools;
using Receptionist.Ai.Training;

namespace Receptionist.Ai;

public sealed class ReceptionistFactory
{
    private readonly IPromptBuilder _promptBuilder;
    private readonly IEmbeddingClient _embeddings; 
    private readonly IEmbeddingCache _embeddingCache;
    private readonly AzureOpenAiOptions _cfg;
    private readonly Func<TenantPromptContext, IBookingStore> _storeFactory;
    private readonly Func<TenantPromptContext, ICalendarProvider> _calendarFactory;
    private readonly Func<TenantPromptContext, ICallTransfer> _transferFactory;
    private readonly Func<TenantPromptContext, IIntakeStore>? _intakeStoreFactory;
    private readonly Func<TenantPromptContext, ITrainingStore>? _trainingStoreFactory;
    private readonly Func<TenantPromptContext, IEmailSender> _emailFactory;
    private readonly Func<TenantPromptContext, ISmsSender> _smsFactory;
    private readonly Func<string, TenantEntry?>? _tenantEntryLookup;

    public ReceptionistFactory(IPromptBuilder promptBuilder, IEmbeddingClient embeddings, IEmbeddingCache embeddingCache, 
        AzureOpenAiOptions cfg, Func<TenantPromptContext, IBookingStore> storeFactory, Func<TenantPromptContext, 
            ICalendarProvider>? calendarFactory = null,
        Func<TenantPromptContext, ICallTransfer>? transferFactory = null,
        Func<TenantPromptContext, IIntakeStore>? intakeStoreFactory = null,
        Func<TenantPromptContext, ITrainingStore>? trainingStoreFactory = null,
        Func<TenantPromptContext, IEmailSender>? emailFactory = null,
        Func<TenantPromptContext, ISmsSender>? smsFactory = null,
        Func<string, TenantEntry?>? tenantEntryLookup = null)
    {
        _promptBuilder = promptBuilder;
        _embeddings = embeddings;
        _embeddingCache = embeddingCache;
        _cfg = cfg;
        _storeFactory = storeFactory;
        _calendarFactory = calendarFactory ?? (_ => new FakeCalendarProvider());
        _transferFactory = transferFactory ?? (_ => new NoOpCallTransfer());
        _intakeStoreFactory = intakeStoreFactory;
        _trainingStoreFactory = trainingStoreFactory;
        _emailFactory = emailFactory ?? (_ => new NoOpEmailSender());
        _smsFactory = smsFactory ?? (_ => new NoOpSmsSender());
        _tenantEntryLookup = tenantEntryLookup;
    }

    // Build ONE isolated receptionist for ONE tenant. This is the Program wiring you already
    // have, lifted here and parameterized by `tenant` + `faq` — so it can run N times.
    public async Task<ReceptionistAgent> CreateAsync(
        TenantPromptContext tenant, string[] faq, CancellationToken ct)
    {
        // 1. systemPrompt 
        var systemPrompt = _promptBuilder.BuildSystemPrompt(tenant);

        // 2. THIS tenant's OWN calendar
        //    (Separate instance per tenant = isolation. Tenant A's holds never touch tenant B's.)
        //var bookingStore = _storeFactory(tenant);
        //var calendar = new Calendar(bookingStore);

        var tenantZone = TimeZoneInfo.FindSystemTimeZoneById(tenant.TimeZoneId);
        var bookingStore = _storeFactory(tenant);
        var calendar = new Calendar(bookingStore, tenant.BusinessHours, calendar: _calendarFactory(tenant), trace: Console.WriteLine, businessTimeZone: tenantZone);

        // 3. THIS tenant's OWN knowledge base
        var knowledge = await new KnowledgeBase(_embeddings, _embeddingCache).BuildAsync(faq, Console.WriteLine, ct);

        // 4. A fresh kernel for this tenant.
        //    Then register THIS tenant's plugins (closing over its own calendar + knowledge)
        var builder = Kernel.CreateBuilder();
        builder.AddAzureOpenAIChatCompletion(deploymentName: _cfg.DeploymentName, endpoint: _cfg.Endpoint, apiKey: _cfg.ApiKey);
        var recorder = new RecordingFilter();
        builder.Services.AddSingleton<IFunctionInvocationFilter>(new ToolTraceFilter(Console.WriteLine));
        //builder.Services.AddSingleton<IFunctionInvocationFilter>(new ToolTraceFilter(VoiceTrace.Line));
        builder.Services.AddSingleton<IFunctionInvocationFilter>(recorder);
        builder.Services.AddSingleton<IFunctionInvocationFilter>(new AmbientToolRecorder());

        var kernel = builder.Build();
        kernel.Plugins.AddFromObject(new BookingPlugin(tenant, calendar), "booking");
        kernel.Plugins.AddFromObject(new KnowledgePlugin(_embeddings, knowledge), "knowledge");
        kernel.Plugins.AddFromObject(new CallControlPlugin(_transferFactory(tenant)), "call");

        // Conditionally wire Health Agency plugins when enabled & stores provided
        var entry = _tenantEntryLookup?.Invoke(tenant.TenantId);
        var flows = entry?.EnabledFlows;
        if (_intakeStoreFactory is not null && entry is not null &&
            (flows is null || flows.ProviderReferral || flows.PatientMessage || flows.JobApplication))
        {
            var intakePlugin = new IntakePlugin(
                entry,
                _intakeStoreFactory(tenant),
                _emailFactory(tenant),
                _smsFactory(tenant));
            kernel.Plugins.AddFromObject(intakePlugin, "intake");
        }

        if (_trainingStoreFactory is not null && entry is not null && flows?.TrainingBooking == true)
        {
            var trainingPlugin = new TrainingPlugin(
                entry,
                _trainingStoreFactory(tenant),
                _smsFactory(tenant));
            kernel.Plugins.AddFromObject(trainingPlugin, "training");
        }

        // 5. Build this tenant's memory + guardrails from `tenant` + `chat`
        var chat = kernel.GetRequiredService<IChatCompletionService>();
        var memory = new SlidingWindowMemory(chat, systemPrompt, 3);
        var inputGuards = new List<IInputGuardrail> { new InstructionOverrideGuardrail(chat, tenant) };
        var outputGuards = new List<IOutputGuardrail> { new ForbiddenTopicsGuardrail(chat, tenant) };

        var engine = new SkConversationEngine(kernel, memory, inputGuards, outputGuards);

        return new ReceptionistAgent
        {
            TenantId = tenant.TenantId,
            SystemPrompt = systemPrompt,
            Engine = engine,
            Kernel = kernel,
            Recorder = recorder
        };
    }
}