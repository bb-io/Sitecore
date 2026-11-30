using Apps.Sitecore.Api;
using Apps.Sitecore.Invocables;
using Apps.Sitecore.Models.Entities;
using Apps.Sitecore.Polling.Memory;
using Apps.Sitecore.Polling.Requests;
using Blackbird.Applications.SDK.Blueprints;
using Blackbird.Applications.Sdk.Common;
using Blackbird.Applications.Sdk.Common.Invocation;
using Blackbird.Applications.Sdk.Common.Polling;
using RestSharp;

namespace Apps.Sitecore.Polling;

[PollingEventList]
public class PollingList(InvocationContext invocationContext) : SitecoreInvocable(invocationContext)
{
    [PollingEvent("On item created", "Polls for items that have been created since the last interaction date"), MultipleEvents]
    public Task<PollingEventResponse<DateMemory, List<PollingItemEntity>>> OnItemsCreated(
        PollingEventRequest<DateMemory> request,
        [PollingEventParameter] PollingItemRequest input)
    {
        var endpoint = $"/Search?locale={input.Locale}&rootPath={input.RootPath}";
        return HandleItemsPolling(request, endpoint, item => item.CreatedAt, true);
    }

    [PollingEvent("On item updated", "Polls for items that have been updated since the last interaction date"), MultipleEvents]
    [BlueprintEventDefinition(BlueprintEvent.ContentCreatedOrUpdated)]
    public Task<PollingEventResponse<DateMemory, List<PollingItemEntity>>> OnItemsUpdated(
        PollingEventRequest<DateMemory> request,
        [PollingEventParameter] PollingItemRequest input)
    {
        var endpoint = $"/Search?locale={input.Locale}&rootPath={input.RootPath}";
        return HandleItemsPolling(request, endpoint, item => item.UpdatedAt, true);
    }

    [PollingEvent("On item assigned to workflow state", "Polls for items that currently have a specific workflow state"), MultipleEvents]
    public Task<PollingEventResponse<DateMemory, List<PollingItemEntity>>> OnItemsWithWorkflowState(
        PollingEventRequest<DateMemory> request,
        [PollingEventParameter] PollingItemRequest input,
        [PollingEventParameter] WorkflowStateRequest workflowStateRequest)
    {
        var endpoint = $"/Search?locale={input.Locale}&rootPath={input.RootPath}&currentStateId={workflowStateRequest.WorkflowStateId}";
        return HandleItemsPolling(request, endpoint, item => item.UpdatedAt, false);
    }

    private async Task<PollingEventResponse<DateMemory, List<PollingItemEntity>>> HandleItemsPolling(
        PollingEventRequest<DateMemory> request,
        string endpoint,
        Func<PollingItemEntity, DateTime> getItemDate,
        bool onlyItemsAfterLastPoll)
    {
        var apiRequest = new SitecoreRequest(endpoint, Method.Get, Creds);
        var items = (await Client.Paginate<PollingItemEntity>(apiRequest)).ToList();

        return SelectItemsToFly(request.Memory, items, getItemDate, onlyItemsAfterLastPoll, DateTime.UtcNow);
    }

    public static PollingEventResponse<DateMemory, List<PollingItemEntity>> SelectItemsToFly(
        DateMemory? memory,
        List<PollingItemEntity> items,
        Func<PollingItemEntity, DateTime> getItemDate,
        bool onlyItemsAfterLastPoll,
        DateTime nowUtc)
    {
        if (items.Count == 0)
            return NoFlight(memory ?? new DateMemory { LastInteractionDate = nowUtc });

        if (memory == null)
            return NoFlight(new DateMemory { LastInteractionDate = items.Max(getItemDate) });

        var itemsToFly = onlyItemsAfterLastPoll
            ? items.Where(item => getItemDate(item) > memory.LastInteractionDate).ToList()
            : items;

        if (itemsToFly.Count == 0)
            return NoFlight(memory);

        memory.LastInteractionDate = itemsToFly.Max(getItemDate);

        return new PollingEventResponse<DateMemory, List<PollingItemEntity>>
        {
            FlyBird = true,
            Memory = memory,
            Result = itemsToFly
        };
    }

    private static PollingEventResponse<DateMemory, List<PollingItemEntity>> NoFlight(DateMemory memory)
        => new()
        {
            FlyBird = false,
            Memory = memory,
            Result = null
        };
}
