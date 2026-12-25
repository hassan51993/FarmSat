import { useEffect, useRef } from 'react';
import L from 'leaflet';
import '@geoman-io/leaflet-geoman-free';
import 'leaflet/dist/leaflet.css';
import '@geoman-io/leaflet-geoman-free/dist/leaflet-geoman.css';
import type { Geometry } from './types';
import { parseViewHash } from './format';

export type Overlay = { url: string; bounds: [[number, number], [number, number]]; opacity: number };

type Props = {
  field: Geometry | null;
  circle: { lat: number; lon: number; radius: number } | null;
  overlay: Overlay | null;
  drawing: boolean;
  onDrawn: (g: Geometry) => void;
};

const EGYPT: L.LatLngExpression = [26.8, 30.8];

export default function MapView({ field, circle, overlay, drawing, onDrawn }: Props) {
  const host = useRef<HTMLDivElement>(null);
  const map = useRef<L.Map | null>(null);
  const fieldLayer = useRef<L.Layer | null>(null);
  const overlayLayer = useRef<L.ImageOverlay | null>(null);
  const onDrawnRef = useRef(onDrawn);
  onDrawnRef.current = onDrawn;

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

  return <div ref={host} className="map" data-testid="map" />;
}
