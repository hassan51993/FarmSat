import { useEffect, useRef } from 'react';
import L from 'leaflet';
import '@geoman-io/leaflet-geoman-free';
import 'leaflet/dist/leaflet.css';
import '@geoman-io/leaflet-geoman-free/dist/leaflet-geoman.css';
import type { Geometry } from './types';
import { parseViewHash } from './format';

export type Overlay = { url: string; bounds: [[number, number], [number, number]]; opacity: number };

export type ManyField = { geometry: Geometry; overlay: Overlay | null; label: string; color: string };

type Props = {
  field: Geometry | null;
  /** Several fields at once: every outline and NDVI picture, a tooltip with its label, and a click that picks it. */
  many?: ManyField[];
  onPick?: (index: number) => void;
  circle: { lat: number; lon: number; radius: number } | null;
  overlay: Overlay | null;
  drawing: boolean;
  onDrawn: (g: Geometry) => void;
  /** Plain words about the spot that was tapped, or null to show nothing. */
  explain?: (lat: number, lon: number) => string | null;
  /** Move the map here (a new object each time, to move again). */
  goTo?: { lat: number; lon: number; zoom: number } | null;
};

const EGYPT: L.LatLngExpression = [26.8, 30.8];

export default function MapView({ field, many, onPick, circle, overlay, drawing, onDrawn, explain, goTo }: Props) {
  const host = useRef<HTMLDivElement>(null);
  const map = useRef<L.Map | null>(null);
  const fieldLayer = useRef<L.Layer | null>(null);
  const overlayLayer = useRef<L.ImageOverlay | null>(null);
  const onDrawnRef = useRef(onDrawn);
  onDrawnRef.current = onDrawn;
  const manyLayer = useRef<L.LayerGroup | null>(null);
  const onPickRef = useRef(onPick);
  onPickRef.current = onPick;
  const explainRef = useRef(explain);
  explainRef.current = explain;
  const drawingRef = useRef(drawing);
  drawingRef.current = drawing;

  useEffect(() => {
    if (!host.current || map.current) return;
    const start = parseViewHash(window.location.hash);
    const m = L.map(host.current, { zoomControl: true }).setView(start ? [start.lat, start.lon] : EGYPT, start ? start.zoom : 6);
    L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
      maxZoom: 19,
      attribution: '&copy; OpenStreetMap contributors',
    }).addTo(m);
    m.attributionControl.addAttribution('Contains modified Copernicus Sentinel data');
    if (m.pm) {
      m.pm.setGlobalOptions({ allowSelfIntersection: false });
      m.on('pm:create', (e: { layer: L.Layer }) => {
        const geo = (e.layer as L.Polygon).toGeoJSON().geometry as Geometry;
        m.removeLayer(e.layer);
        onDrawnRef.current(geo);
      });
    }
    m.on('click', (e: L.LeafletMouseEvent) => {
      if (drawingRef.current) return;
      const text = explainRef.current?.(e.latlng.lat, e.latlng.lng);
      if (!text) return;
      const el = document.createElement('div');
      el.textContent = text;
      el.setAttribute('data-testid', 'spot');
      L.popup({ className: 'farmsat-spot' }).setLatLng(e.latlng).setContent(el).openOn(m);
    });
    map.current = m;
    return () => {
      m.remove();
      map.current = null;
    };
  }, []);

  useEffect(() => {
    const m = map.current;
    if (!m?.pm) return;
    if (drawing) m.pm.enableDraw('Polygon', { snappable: false, templineStyle: { color: '#1a9850' }, hintlineStyle: { color: '#1a9850', dashArray: [5, 5] } });
    else m.pm.disableDraw();
  }, [drawing]);

  useEffect(() => {
    const m = map.current;
    if (!m) return;
    if (fieldLayer.current) m.removeLayer(fieldLayer.current);
    fieldLayer.current = null;
    const style = { color: '#0b3d1f', weight: 2, fill: false, className: 'farmsat-field' };
    if (field) {
      const layer = L.geoJSON(field as GeoJSON.Polygon, { style }).addTo(m);
      fieldLayer.current = layer;
      m.fitBounds(layer.getBounds(), { padding: [40, 40], maxZoom: 16 });
    } else if (circle) {
      const layer = L.circle([circle.lat, circle.lon], { radius: circle.radius, ...style }).addTo(m);
      fieldLayer.current = layer;
      m.fitBounds(layer.getBounds(), { padding: [40, 40], maxZoom: 16 });
    }
  }, [field, circle]);

  useEffect(() => {
    const m = map.current;
    if (!m) return;
    if (overlayLayer.current) m.removeLayer(overlayLayer.current);
    overlayLayer.current = null;
    if (overlay) {
      overlayLayer.current = L.imageOverlay(overlay.url, overlay.bounds, {
        opacity: overlay.opacity,
        className: 'farmsat-overlay',
        alt: 'satellite overlay',
      }).addTo(m);
      fieldLayer.current && (fieldLayer.current as L.Path).bringToFront?.();
    }
  }, [overlay?.url, overlay?.bounds?.[0]?.[0], overlay?.bounds?.[1]?.[1]]);

  useEffect(() => {
    overlayLayer.current?.setOpacity(overlay?.opacity ?? 1);
  }, [overlay?.opacity]);

  useEffect(() => {
    const m = map.current;
    if (!m) return;
    manyLayer.current?.remove();
    manyLayer.current = null;
    if (!many?.length) return;
    const group = L.layerGroup().addTo(m);
    const bounds = L.latLngBounds([]);
    many.forEach((f, i) => {
      if (f.overlay) L.imageOverlay(f.overlay.url, f.overlay.bounds, { opacity: f.overlay.opacity, className: 'farmsat-overlay', alt: f.label }).addTo(group);
      const outline = L.geoJSON(f.geometry as GeoJSON.Polygon, {
        style: { color: f.color, weight: 2.5, fillOpacity: 0, className: 'farmsat-field' },
      }).addTo(group);
      outline.bindTooltip(f.label, { sticky: true });
      outline.on('click', () => onPickRef.current?.(i));
      bounds.extend(outline.getBounds());
    });
    manyLayer.current = group;
    if (!field && bounds.isValid()) m.fitBounds(bounds, { padding: [40, 40], maxZoom: 16 });
  }, [many]);

  useEffect(() => {
    if (goTo) map.current?.setView([goTo.lat, goTo.lon], goTo.zoom);
  }, [goTo]);

  return <div ref={host} className="map" data-testid="map" />;
}
