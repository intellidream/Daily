-- Allow 'linux' as a first-class Orbit Constellation platform in public.orbit_devices.
-- Safe to apply once all active iOS, macOS, and Android clients include defensive
-- platform decoding and native 'linux' enum support.

ALTER TABLE public.orbit_devices
  DROP CONSTRAINT IF EXISTS orbit_devices_platform_check;

ALTER TABLE public.orbit_devices
  ADD CONSTRAINT orbit_devices_platform_check
  CHECK (platform IN ('ios', 'android', 'macos', 'windows', 'watchos', 'wearos', 'linux'));
