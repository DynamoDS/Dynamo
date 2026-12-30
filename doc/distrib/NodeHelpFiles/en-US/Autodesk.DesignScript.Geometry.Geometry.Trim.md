## In Depth
Geometry Trim functions similarly to the Geometry Split Node in that it inputs a Tool – any type of Geometry that you will be trimming another Geometry with – and a Geometry, but returns only a single fragment of the Geometry. The fragment closest to the pick Point is removed. In this example, one Cone is trimmed by another; the pick Point is at the cone's tip, so the tip is removed and the lower portion remains.
___
## Example File

![Trim](./Autodesk.DesignScript.Geometry.Geometry.Trim_img.jpg)

