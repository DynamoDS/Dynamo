## In Depth
Major Axis will return the longer of the two axes of the ellipse. The axis is output as a vector, which has a magnitude equal to the larger of the two radii. Note that Major and Minor axes are determined by length, not by direction. That is, the major axis might correspond to the xAxisRadius of one ellipse, but the yAxisRadius of a different ellipse. In the example, we first create an ellipse with Ellipse.ByPlaneRadii, using the YZ plane and two number sliders. We then use Major Axis to extract the major axis of the ellipse.
___
## Example File

![MajorAxis](./Autodesk.DesignScript.Geometry.Ellipse.MajorAxis_img.jpg)

