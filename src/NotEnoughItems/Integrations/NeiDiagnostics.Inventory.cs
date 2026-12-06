using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NotEnoughItems;

internal static partial class NeiDiagnostics
{
    internal static string Label(Item? item)
    {
        if (!item) return ReferenceEquals(item, null) ? "none" : "destroyed";
        var live = item!;
        var parent = live.transform.parent;
        var collider = live.GetComponent<Collider2D>();
        var physics = live.GetComponent<Rigidbody2D>();
        return FormattableString.Invariant(
            $"id={Value(live.id)} instance={live.GetInstanceID()} active={live.gameObject.activeInHierarchy} parent={(parent ? parent.GetInstanceID() : 0)} slot={live.transform.GetSiblingIndex()} condition={live.condition:R} favorite={live.favourited} collider={(collider ? collider.enabled.ToString() : "none")} simulated={(physics ? physics.simulated.ToString() : "none")}");
    }

    internal static IEnumerable<string> Inventory(PlayerCamera? camera)
    {
        if (!camera || !camera!.body) yield break;
        var body = camera.body;
        yield return $"body={body.GetInstanceID()} radial={camera.radialOpen} crafting={camera.craftingPanel && camera.craftingPanel.activeInHierarchy} selectedRecipe={camera.selectedRecipe} drag={Label(camera.dragItem)}";
        foreach (var item in body.GetAllItemsThorough())
        {
            if (!item) continue;
            yield return "carried " + Label(item);
            if (item.TryGetComponent<WaterContainerItem>(out var vessel) && vessel.stack != null)
                foreach (var liquid in vessel.stack)
                    if (liquid != null)
                        yield return FormattableString.Invariant($"liquid item={item.GetInstanceID()} id={Value(liquid.liquidId)} amount={liquid.amount:R}");
        }

        if (camera.currentContainer && camera.containerMenu && camera.containerMenu.activeInHierarchy)
        {
            foreach (var row in camera.containerUnloadButtons)
                yield return "container_row " + Label(row && row.TryGetComponent<InvButton>(out var button) ? button.refItem : null);
            foreach (Transform child in camera.currentContainer.transform)
                if (child.TryGetComponent<Item>(out var item)) yield return "container_item " + Label(item);
        }
        if (camera.radialOpen && camera.unwearButtons != null)
        {
            foreach (var row in camera.unwearButtons)
                yield return "wearable_row " + Label(row && row.TryGetComponent<InvButton>(out var button) ? button.refItem : null);
            foreach (var item in body.GetAllWearables()) yield return "worn " + Label(item);
        }
    }

    internal static string DragState(PlayerCamera camera, Item item, Transform? originContainer)
    {
        try { return DescribeDragState(camera, item, originContainer); }
        catch (Exception error) { return "capture_failed error=" + Value(error.GetBaseException().Message); }
    }

    private static string DescribeDragState(PlayerCamera camera, Item item, Transform? originContainer)
    {
        var body = camera ? camera.body : null;
        var container = camera && camera.currentContainer ? camera.currentContainer.transform : null;
        var drag = camera ? camera.dragItem : null;
        var preview = camera ? camera.dragImage : null;
        var transform = item ? item.transform : null;
        string ownership = $"body={Instance(body)} carried={(transform && body && body!.GetAllItemsThorough().Contains(item))}" +
            $" worn={(transform && body && body!.GetAllWearables().Contains(item))} under_body={Under(body ? body!.transform : null)}" +
            $" container={Instance(container)} in_container={Under(container)} origin_container={Instance(originContainer)} in_origin_container={Under(originContainer)}";
        string pointer = $"camera={Instance(camera)} radial={(camera && camera.radialOpen)}" +
            $" container_open={(camera && camera.containerMenu && camera.containerMenu.activeInHierarchy)}" +
            $" drag_ref={Instance(drag)} drag_ref_same={ReferenceEquals(drag, item)}" +
            $" preview={Instance(preview)} preview_enabled={(preview && preview!.enabled)} preview_active={(preview && preview!.isActiveAndEnabled)}" +
            $" preview_sprite={Instance(preview ? preview!.sprite : null)}";
        if (!transform) return $"item_state=destroyed {ownership} {pointer}";
        var collider = item.GetComponent<Collider2D>();
        var physics = item.GetComponent<Rigidbody2D>();
        var position = transform!.position;
        return $"item_state=live {ownership} {pointer} parent={Instance(transform.parent)} slot={transform.GetSiblingIndex()}" +
            $" active_self={item.gameObject.activeSelf} active={item.gameObject.activeInHierarchy}" +
            $" collider={(collider ? collider.enabled.ToString() : "none")} simulated={(physics ? physics.simulated.ToString() : "none")}" +
            $" body_type={(physics ? physics.bodyType.ToString() : "none")}" +
            FormattableString.Invariant($" position=({position.x:R},{position.y:R},{position.z:R})");

        bool Under(Transform? root) => transform && root && transform != root && transform!.IsChildOf(root);
        static int Instance(UnityEngine.Object? obj) => obj ? obj!.GetInstanceID() : 0;
    }
}
